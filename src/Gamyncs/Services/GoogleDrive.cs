using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gamyncs.Core;

namespace Gamyncs.Services;

/// <summary>A file in Drive. GameId/SlotId are Gamyncs' hidden tags (null on untagged files).</summary>
public sealed record DriveItem(string Id, string Name, string? GameId, string? SlotId);

/// <summary>
/// Google sign-in (browser popup, loopback redirect + PKCE) and the few Drive calls Gamyncs needs.
/// Uses only the drive.file permission: the app can see the files it created, nothing else.
/// </summary>
public sealed class GoogleDrive
{
    // ---- OAuth client --------------------------------------------------------------------------
    // Fill these in after creating the Google Cloud project (see docs/GOOGLE_SETUP.md),
    // or drop the downloaded "client_secret*.json" next to Gamyncs.exe as "google-client.json".
    private const string BuiltInClientId = "<GOOGLE_CLIENT_ID>";
    private const string BuiltInClientSecret = "<GOOGLE_CLIENT_SECRET>";

    private const string Scope = "https://www.googleapis.com/auth/drive.file openid email";
    private const string FolderName = "Gamyncs";

    public static GoogleDrive Instance { get; } = new();

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private string? _accessToken;
    private DateTime _accessExpiresUtc;
    private string? _folderId;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    public bool IsSignedIn => File.Exists(AppPaths.TokenFile);

    public static (string Id, string Secret) Client()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "google-client.json");
        if (File.Exists(file))
        {
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(file))!;
                var inner = node["installed"] ?? node;
                var id = inner["client_id"]?.GetValue<string>();
                var secret = inner["client_secret"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(id)) return (id, secret ?? "");
            }
            catch (Exception ex) { Log.Write("google-client.json unreadable: " + ex.Message); }
        }
        return (BuiltInClientId, BuiltInClientSecret);
    }

    public static bool IsConfigured => !Client().Id.StartsWith("<");

    // ---- Sign in / out -------------------------------------------------------------------------

    /// <summary>Opens Google's sign-in page in the user's browser and waits for the result.</summary>
    public async Task<string> SignInAsync(CancellationToken ct)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Google sign-in is not set up in this build yet (missing app ID).");

        var (clientId, secret) = Client();
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirect = $"http://127.0.0.1:{port}/";
            var url = "https://accounts.google.com/o/oauth2/v2/auth" +
                      $"?client_id={Uri.EscapeDataString(clientId)}" +
                      $"&redirect_uri={Uri.EscapeDataString(redirect)}" +
                      "&response_type=code" +
                      $"&scope={Uri.EscapeDataString(Scope)}" +
                      $"&code_challenge={challenge}&code_challenge_method=S256" +
                      $"&state={state}&access_type=offline&prompt=consent";
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));

            string? code = null, error = null;
            while (code == null && error == null)
            {
                using var client = await listener.AcceptTcpClientAsync(timeout.Token);
                using var stream = client.GetStream();
                var reader = new StreamReader(stream, Encoding.ASCII);
                var requestLine = await reader.ReadLineAsync(timeout.Token) ?? "";
                var target = requestLine.Split(' ').ElementAtOrDefault(1) ?? "/";
                var query = ParseQuery(target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "");

                if (!query.ContainsKey("code") && !query.ContainsKey("error"))
                {
                    await Respond(stream, 404, "Not found");
                    continue; // e.g. favicon request
                }
                if (query.GetValueOrDefault("state") != state) { error = "state mismatch"; }
                else if (query.TryGetValue("error", out var e)) error = e;
                else code = query["code"];

                await Respond(stream, 200, error == null
                    ? Page("Signed in to Gamyncs", "You can close this tab and go back to Gamyncs.")
                    : Page("Sign-in cancelled", "Gamyncs was not connected. You can close this tab."));
            }
            if (error != null) throw new OperationCanceledException("Google sign-in was cancelled (" + error + ").");

            var form = new Dictionary<string, string>
            {
                ["code"] = code!, ["client_id"] = clientId, ["client_secret"] = secret,
                ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier,
            };
            var json = await PostForm("https://oauth2.googleapis.com/token", form, ct);
            var refresh = json["refresh_token"]?.GetValue<string>()
                          ?? throw new InvalidOperationException("Google did not return a refresh token.");
            _accessToken = json["access_token"]!.GetValue<string>();
            _accessExpiresUtc = DateTime.UtcNow.AddSeconds(json["expires_in"]!.GetValue<int>() - 60);
            Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.TokenFile)!);
            File.WriteAllBytes(AppPaths.TokenFile, Native.Protect(Encoding.UTF8.GetBytes(refresh)));

            var email = EmailFromIdToken(json["id_token"]?.GetValue<string>()) ?? "your Google account";
            Config.Current.GoogleEmail = email;
            Config.Save();
            _folderId = null;
            _gameFolders.Clear();
            return email;
        }
        finally { listener.Stop(); }
    }

    public async Task SignOutAsync()
    {
        try
        {
            var refresh = ReadRefreshToken();
            if (refresh != null)
                await Http.PostAsync("https://oauth2.googleapis.com/revoke?token=" + Uri.EscapeDataString(refresh), null);
        }
        catch { /* offline: still sign out locally */ }
        try { File.Delete(AppPaths.TokenFile); } catch { }
        _accessToken = null; _folderId = null; _gameFolders.Clear();
        Config.Current.GoogleEmail = null;
        Config.Save();
    }

    private static string? ReadRefreshToken()
    {
        try
        {
            return File.Exists(AppPaths.TokenFile)
                ? Encoding.UTF8.GetString(Native.Unprotect(File.ReadAllBytes(AppPaths.TokenFile)))
                : null;
        }
        catch { return null; }
    }

    private async Task<string> AccessTokenAsync(CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken != null && DateTime.UtcNow < _accessExpiresUtc) return _accessToken;
            var refresh = ReadRefreshToken() ?? throw new InvalidOperationException("Not signed in to Google.");
            var (id, secret) = Client();
            var json = await PostForm("https://oauth2.googleapis.com/token", new Dictionary<string, string>
            {
                ["client_id"] = id, ["client_secret"] = secret,
                ["refresh_token"] = refresh, ["grant_type"] = "refresh_token",
            }, ct);
            _accessToken = json["access_token"]!.GetValue<string>();
            _accessExpiresUtc = DateTime.UtcNow.AddSeconds(json["expires_in"]!.GetValue<int>() - 60);
            return _accessToken;
        }
        finally { _tokenLock.Release(); }
    }

    // ---- Drive files ---------------------------------------------------------------------------

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> make, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            using var req = make();
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(ct));
            var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (res.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { _accessToken = null; res.Dispose(); continue; }
            if (((int)res.StatusCode == 429 || (int)res.StatusCode >= 500) && attempt < 3)
            {
                res.Dispose();
                await Task.Delay(1000 * (1 << attempt), ct);
                continue;
            }
            return res;
        }
    }

    private static async Task Ensure(HttpResponseMessage res)
    {
        if (res.IsSuccessStatusCode) return;
        var body = await res.Content.ReadAsStringAsync();
        throw new HttpRequestException($"Google Drive error {(int)res.StatusCode}: {Trim(body)}");
    }

    private const string FolderMime = "application/vnd.google-apps.folder";
    private const string Files = "https://www.googleapis.com/drive/v3/files";

    /// <summary>The "Gamyncs" folder in My Drive (created on first use).</summary>
    public async Task<string> FolderIdAsync(CancellationToken ct)
    {
        if (_folderId != null) return _folderId;
        var found = await QueryAsync($"name='{FolderName}' and mimeType='{FolderMime}' and 'root' in parents and trashed=false", ct);
        if (found.Count == 0) // older versions didn't require it to be at the top of My Drive
            found = await QueryAsync($"name='{FolderName}' and mimeType='{FolderMime}' and trashed=false", ct);
        if (found.Count > 0) return _folderId = found[0].Id;
        return _folderId = await CreateFolderAsync(FolderName, null, null, ct);
    }

    /// <summary>
    /// A game's own folder inside "Gamyncs", named after the game. It's found by the game's id
    /// (stored as a hidden property), so renaming the game just renames the folder.
    /// </summary>
    public async Task<string> GameFolderIdAsync(string gameId, string gameName, CancellationToken ct)
    {
        var name = FolderSafe(gameName);
        if (_gameFolders.TryGetValue(gameId, out var cached) && cached.Name == name) return cached.Id;

        var root = await FolderIdAsync(ct);
        var found = await QueryAsync($"'{root}' in parents and mimeType='{FolderMime}' and trashed=false and " +
                                     $"appProperties has {{ key='{GameKey}' and value='{Esc(gameId)}' }}", ct);
        string id;
        if (found.Count == 0) id = await CreateFolderAsync(name, root, new() { [GameKey] = gameId }, ct);
        else
        {
            id = found[0].Id;
            if (found[0].Name != name) await UpdateMetadataAsync(id, new JsonObject { ["name"] = name }, null, null, ct);
        }
        _gameFolders[gameId] = (id, name);
        return id;
    }

    /// <summary>Finds a game's folder without creating it (null if there is none).</summary>
    public async Task<string?> FindGameFolderAsync(string gameId, CancellationToken ct)
    {
        if (_gameFolders.TryGetValue(gameId, out var cached)) return cached.Id;
        var root = await FolderIdAsync(ct);
        var found = await QueryAsync($"'{root}' in parents and mimeType='{FolderMime}' and trashed=false and " +
                                     $"appProperties has {{ key='{GameKey}' and value='{Esc(gameId)}' }}", ct);
        return found.Count > 0 ? found[0].Id : null;
    }

    public const string GameKey = "gamyncsGame";
    public const string SlotKey = "gamyncsSlot";
    private readonly Dictionary<string, (string Id, string Name)> _gameFolders = new();

    /// <summary>Files (not folders) directly inside a folder.</summary>
    public Task<List<DriveItem>> ListAsync(string folderId, CancellationToken ct) =>
        QueryAsync($"'{folderId}' in parents and mimeType!='{FolderMime}' and trashed=false", ct);

    private async Task<List<DriveItem>> QueryAsync(string q, CancellationToken ct)
    {
        var result = new List<DriveItem>();
        string? page = null;
        do
        {
            var url = $"{Files}?pageSize=1000&fields=nextPageToken,files(id,name,appProperties)&q=" + Uri.EscapeDataString(q) +
                      (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct);
            await Ensure(res);
            var json = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!;
            foreach (var f in json["files"]!.AsArray())
            {
                var props = f!["appProperties"];
                result.Add(new DriveItem(f["id"]!.GetValue<string>(), f["name"]!.GetValue<string>(),
                    props?[GameKey]?.GetValue<string>(), props?[SlotKey]?.GetValue<string>()));
            }
            page = json["nextPageToken"]?.GetValue<string>();
        } while (page != null);
        return result;
    }

    private async Task<string> CreateFolderAsync(string name, string? parent, Dictionary<string, string>? props, CancellationToken ct)
    {
        var meta = new JsonObject { ["name"] = name, ["mimeType"] = FolderMime };
        if (parent != null) meta["parents"] = new JsonArray(parent);
        if (props != null) meta["appProperties"] = Props(props);
        using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, Files + "?fields=id")
        { Content = new StringContent(meta.ToJsonString(), Encoding.UTF8, "application/json") }, ct);
        await Ensure(res);
        return JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!["id"]!.GetValue<string>();
    }

    /// <summary>Renames / moves / tags a file without touching its contents.</summary>
    public async Task UpdateMetadataAsync(string fileId, JsonObject meta, string? addParent, string? removeParent, CancellationToken ct)
    {
        var url = $"{Files}/{fileId}?fields=id" +
                  (addParent != null ? "&addParents=" + addParent : "") +
                  (removeParent != null ? "&removeParents=" + removeParent : "");
        using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, url)
        { Content = new StringContent(meta.ToJsonString(), Encoding.UTF8, "application/json") }, ct);
        await Ensure(res);
    }

    public async Task DownloadToFileAsync(string fileId, string path, CancellationToken ct)
    {
        using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{Files}/{fileId}?alt=media"), ct);
        await Ensure(res);
        var tmp = path + ".download";
        await using (var fs = File.Create(tmp)) await res.Content.CopyToAsync(fs, ct);
        File.Move(tmp, path, true);
    }

    public async Task<string> DownloadTextAsync(string fileId, CancellationToken ct)
    {
        using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{Files}/{fileId}?alt=media"), ct);
        await Ensure(res);
        return await res.Content.ReadAsStringAsync(ct);
    }

    /// <summary>Creates (in <paramref name="parentId"/>) or replaces a file. Resumable, works for any size.</summary>
    public async Task<string> UploadAsync(string name, Func<HttpContent> content, string mime, string? existingId,
        string parentId, Dictionary<string, string>? props, CancellationToken ct)
    {
        string sessionUrl;
        var meta = new JsonObject { ["name"] = name };
        if (existingId == null) meta["parents"] = new JsonArray(parentId);
        if (props != null) meta["appProperties"] = Props(props);

        using (var start = await SendAsync(() =>
               {
                   var r = new HttpRequestMessage(existingId == null ? HttpMethod.Post : HttpMethod.Patch,
                       existingId == null
                           ? "https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable&fields=id"
                           : $"https://www.googleapis.com/upload/drive/v3/files/{existingId}?uploadType=resumable&fields=id")
                   { Content = new StringContent(meta.ToJsonString(), Encoding.UTF8, "application/json") };
                   r.Headers.Add("X-Upload-Content-Type", mime);
                   return r;
               }, ct))
        {
            if (existingId != null && start.StatusCode == HttpStatusCode.NotFound)
                return await UploadAsync(name, content, mime, null, parentId, props, ct); // removed in Drive: recreate
            await Ensure(start);
            sessionUrl = start.Headers.Location?.ToString() ?? throw new HttpRequestException("Drive did not start the upload.");
        }

        using var put = await SendAsync(() =>
        {
            var c = content();
            c.Headers.ContentType = new MediaTypeHeaderValue(mime);
            return new HttpRequestMessage(HttpMethod.Put, sessionUrl) { Content = c };
        }, ct);
        await Ensure(put);
        return JsonNode.Parse(await put.Content.ReadAsStringAsync(ct))!["id"]!.GetValue<string>();
    }

    public Task<string> UploadFileAsync(string name, string path, string mime, string? existingId, string parentId,
        Dictionary<string, string>? props, CancellationToken ct) =>
        UploadAsync(name, () => new StreamContent(File.OpenRead(path)), mime, existingId, parentId, props, ct);

    public Task<string> UploadTextAsync(string name, string text, string? existingId, string parentId, CancellationToken ct) =>
        UploadAsync(name, () => new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "application/json", existingId, parentId, null, ct);

    /// <summary>Deletes a file for good (used for saves the user deleted).</summary>
    public async Task DeleteAsync(string fileId, CancellationToken ct)
    {
        using var res = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"{Files}/{fileId}"), ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return;
        await Ensure(res);
    }

    /// <summary>Moves a file or folder to the Drive trash (can be restored for 30 days).</summary>
    public async Task TrashAsync(string fileId, CancellationToken ct)
    {
        try { await UpdateMetadataAsync(fileId, new JsonObject { ["trashed"] = true }, null, null, ct); }
        catch (HttpRequestException ex) when (ex.Message.Contains(" 404")) { }
    }

    public void ForgetGameFolder(string gameId) => _gameFolders.Remove(gameId);

    private static JsonObject Props(Dictionary<string, string> props)
    {
        var o = new JsonObject();
        foreach (var (k, v) in props) o[k] = v;
        return o;
    }

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    /// <summary>Folder/file name that is valid and readable everywhere (Drive itself allows almost anything).</summary>
    public static string FolderSafe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length == 0 ? "Game" : name;
    }
    // ---- helpers -------------------------------------------------------------------------------

    private static async Task<JsonNode> PostForm(string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var res = await Http.PostAsync(url, new FormUrlEncodedContent(form), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            if (body.Contains("invalid_grant"))
            {
                try { File.Delete(AppPaths.TokenFile); } catch { }
                throw new InvalidOperationException("Your Google sign-in expired. Please sign in again.");
            }
            throw new HttpRequestException($"Google sign-in error {(int)res.StatusCode}: {Trim(body)}");
        }
        return JsonNode.Parse(body)!;
    }

    private static string? EmailFromIdToken(string? idToken)
    {
        try
        {
            var payload = idToken!.Split('.')[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
            return doc.RootElement.GetProperty("email").GetString();
        }
        catch { return null; }
    }

    private static Dictionary<string, string> ParseQuery(string q) =>
        q.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : "");

    private static async Task Respond(NetworkStream s, int status, string html)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(head);
        await s.WriteAsync(body);
        await s.FlushAsync();
    }

    private static string Page(string title, string text) =>
        "<!doctype html><html><head><meta charset=utf-8><title>Gamyncs</title></head>" +
        "<body style=\"font-family:Tahoma,Verdana,sans-serif;background:#ECE9D8;margin:0\">" +
        "<div style=\"max-width:420px;margin:80px auto;border:3px solid #0831D9;background:#ECE9D8\">" +
        "<div style=\"background:#0A5BD8;color:#fff;font-weight:bold;padding:6px 10px\">Gamyncs</div>" +
        $"<div style=\"padding:18px 16px;font-size:13px\"><b>{WebUtility.HtmlEncode(title)}</b><p>{WebUtility.HtmlEncode(text)}</p></div>" +
        "</div></body></html>";

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string Trim(string s) => s.Length > 300 ? s[..300] : s;
}

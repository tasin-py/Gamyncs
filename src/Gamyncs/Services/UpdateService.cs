using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json.Nodes;
using Gamyncs.Core;

namespace Gamyncs.Services;

public static class AppInfo
{
    public const string Name = "Gamyncs";
    public const string Description = "A tiny game launcher that keeps your save files in sync between your PCs using your own Google Drive.";
    public const string License = "MIT License";
    public const string Author = "Tasin";
    public const string BuyMeACoffeeUrl = "https://www.supportkori.com/tasinpy";
    public const string AuthorGitHubUrl = "https://github.com/tasin-py";

    public const string RepoSlug = "tasin-py/Gamyncs";
    public static string RepoUrl => RepoSlug.StartsWith("<") ? RepoSlug : "https://github.com/" + RepoSlug;
    public static bool RepoConfigured => !RepoSlug.StartsWith("<");

    public static Version Version =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0);

    public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
}

public sealed record UpdateInfo(Version Version, string Tag, string DownloadUrl, string AssetName, string Notes);

/// <summary>Checks GitHub Releases and installs a newer version in one click.</summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Gamyncs-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>Returns the newer release, or null when already up to date.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        if (!AppInfo.RepoConfigured)
            throw new InvalidOperationException("The update address is not set in this build yet.");

        using var res = await Http.GetAsync($"https://api.github.com/repos/{AppInfo.RepoSlug}/releases/latest", ct);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no releases yet
        res.EnsureSuccessStatusCode();
        var json = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!;
        var tag = json["tag_name"]?.GetValue<string>() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
        var current = AppInfo.Version;
        if (new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) <= new Version(current.Major, current.Minor, Math.Max(current.Build, 0)))
            return null;

        // Installed copies update with the installer (keeps Add/Remove Programs right);
        // portable copies prefer the zip. Either falls back to the other.
        var assets = json["assets"]?.AsArray().Select(a => (Name: a!["name"]!.GetValue<string>(),
            Url: a["browser_download_url"]!.GetValue<string>())).ToList() ?? new();
        bool installed = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));
        var order = installed ? new[] { ".exe", ".zip" } : new[] { ".zip", ".exe" };
        (string Name, string Url) pick = default;
        foreach (var ext in order)
        {
            pick = assets.FirstOrDefault(a => a.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
            if (pick.Name != null) break;
        }
        if (pick.Name == null) return null;
        return new UpdateInfo(v, tag, pick.Url!, pick.Name, json["body"]?.GetValue<string>() ?? "");
    }

    /// <summary>Downloads the update, then replaces this app and restarts it. The app exits after calling this.</summary>
    public static async Task InstallAsync(UpdateInfo info, IProgress<int>? progress, CancellationToken ct = default)
    {
        var work = Path.Combine(Path.GetTempPath(), "Gamyncs-update-" + info.Tag);
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var file = Path.Combine(work, info.AssetName);

        using (var res = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            var total = res.Content.Headers.ContentLength ?? 0;
            await using var src = await res.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(file);
            var buf = new byte[81920]; long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((int)(done * 100 / total));
            }
        }

        var appDir = AppContext.BaseDirectory.TrimEnd('\\');
        var exe = AppPaths.ExePath;
        var pid = Environment.ProcessId;

        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // Installer: run it silently; it relaunches the app.
            Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
            return;
        }

        var extracted = Path.Combine(work, "files");
        ZipFile.ExtractToDirectory(file, extracted);
        // If the zip has a single top folder, use it.
        var dirs = Directory.GetDirectories(extracted);
        if (dirs.Length == 1 && Directory.GetFiles(extracted).Length == 0) extracted = dirs[0];

        // Small script: wait for us to exit, copy new files over, start again.
        var script = Path.Combine(work, "apply-update.cmd");
        File.WriteAllText(script,
            "@echo off\r\n" +
            $":wait\r\ntasklist /FI \"PID eq {pid}\" | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)\r\n" +
            $"robocopy \"{extracted}\" \"{appDir}\" /E /R:3 /W:1 /NFL /NDL /NJH /NJS >nul\r\n" +
            $"start \"\" \"{exe}\"\r\n" +
            "exit\r\n");
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
        {
            CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden,
        });
    }
}


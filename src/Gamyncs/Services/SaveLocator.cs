using System.Diagnostics;
using System.Text.RegularExpressions;
using Gamyncs.Core;
using Microsoft.Win32;

namespace Gamyncs.Services;

public sealed record SaveCandidate(string Path, string Reason, int Score, int FileCount, DateTime LastChange);

/// <summary>Figures out a game's name and where it keeps its saves.</summary>
public static partial class SaveLocator
{
    /// <summary>Known save locations for some popular games, keyed by exe file name.</summary>
    private static readonly Dictionary<string, string[]> KnownByExe = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gta3.exe"] = new[] { @"%DOCUMENTS%\GTA3 User Files" },
        ["gta-vc.exe"] = new[] { @"%DOCUMENTS%\GTA Vice City User Files" },
        ["gta_sa.exe"] = new[] { @"%DOCUMENTS%\GTA San Andreas User Files" },
        ["gta5.exe"] = new[] { @"%DOCUMENTS%\Rockstar Games\GTA V\Profiles" },
        ["playgtav.exe"] = new[] { @"%DOCUMENTS%\Rockstar Games\GTA V\Profiles" },
        ["gtaiv.exe"] = new[] { @"%LOCALAPPDATA%\Rockstar Games\GTA IV\savegames" },
        ["witcher3.exe"] = new[] { @"%DOCUMENTS%\The Witcher 3\gamesaves" },
        ["skyrimse.exe"] = new[] { @"%DOCUMENTS%\My Games\Skyrim Special Edition\Saves" },
        ["fallout4.exe"] = new[] { @"%DOCUMENTS%\My Games\Fallout4\Saves" },
        ["hollow_knight.exe"] = new[] { @"%LOCALAPPDATALOW%\Team Cherry\Hollow Knight" },
        ["terraria.exe"] = new[] { @"%DOCUMENTS%\My Games\Terraria" },
        ["stardew valley.exe"] = new[] { @"%APPDATA%\StardewValley\Saves" },
    };

    private static readonly string[] StopWords =
        { "the", "and", "for", "game", "games", "edition", "launcher", "exe", "x64", "win64", "win32", "shipping", "remastered" };

    private static readonly string[] SaveHints =
        { "save", "saves", "savegame", "savegames", "savedata", "profiles", "userdata", "gamesaves", "user files" };

    /// <summary>Best guess at a friendly game name from the exe.</summary>
    public static string GuessName(string exePath)
    {
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(exePath);
            foreach (var cand in new[] { vi.ProductName, vi.FileDescription })
            {
                var c = Clean(cand);
                if (c.Length >= 3 && !IsGeneric(c)) return c;
            }
        }
        catch { }
        var folder = new DirectoryInfo(Path.GetDirectoryName(exePath)!);
        // skip generic folders like "bin", "Binaries\Win64"
        while (folder.Parent != null && IsGeneric(folder.Name)) folder = folder.Parent;
        return Clean(folder.Name);
    }

    private static bool IsGeneric(string s)
    {
        var l = s.ToLowerInvariant();
        return l is "bin" or "binaries" or "win64" or "win32" or "x64" or "x86" or "game" or "release"
            || l.Contains("microsoft") || l.Contains("unreal engine") || l.Contains("bootstrap") || l.Contains("launcher");
    }

    private static string Clean(string? s) =>
        string.IsNullOrWhiteSpace(s) ? "" : Regex.Replace(s.Replace("®", "").Replace("™", "").Replace("©", ""), @"\s+", " ").Trim();

    private static List<string> Tokens(string name, string exePath)
    {
        var words = Regex.Split((name + " " + Path.GetFileNameWithoutExtension(exePath)).ToLowerInvariant(), @"[^a-z0-9]+")
            .Where(w => w.Length >= 3 && !StopWords.Contains(w))
            .Distinct().ToList();
        return words;
    }

    /// <summary>Looks in known places and common folders. Never decides on its own: the user confirms.</summary>
    public static List<SaveCandidate> FindCandidates(string exePath, string gameName)
    {
        var results = new Dictionary<string, SaveCandidate>(StringComparer.OrdinalIgnoreCase);
        void Add(string path, string reason, int score)
        {
            if (!Directory.Exists(path)) return;
            var (count, last) = Stats(path);
            if (count == 0) return;
            if (results.TryGetValue(path, out var existing) && existing.Score >= score) return;
            results[path] = new SaveCandidate(path, reason, score, count, last);
        }

        // 1. Built-in list
        if (KnownByExe.TryGetValue(Path.GetFileName(exePath), out var known))
            foreach (var t in known) Add(PathTemplates.FromTemplate(t), "From Gamyncs' list of known games", 100);

        // 2. Steam cloud folder
        foreach (var p in SteamUserDataFolders(exePath)) Add(p, "Steam save folder for this game", 70);

        // 3. Common folders, matched by name
        var tokens = Tokens(gameName, exePath);
        if (tokens.Count > 0)
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var roots = new (string Dir, int Depth)[]
            {
                (docs, 2), (Path.Combine(docs, "My Games"), 1), (KnownFolders.SavedGames, 2),
                (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), 2),
                (KnownFolders.LocalLow, 2),
                (Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), 2),
                (Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), 2),
            };
            foreach (var (root, depth) in roots)
                foreach (var dir in SafeDirs(root, depth))
                {
                    var rel = Path.GetRelativePath(root, dir).ToLowerInvariant();
                    int matched = tokens.Count(t => rel.Contains(t));
                    if (matched == 0) continue;
                    // Name match is capped so that a real save folder always outranks a settings/cache folder.
                    int score = Math.Min(20 + matched * 15, 80);
                    var savesSub = SaveHints.Select(h => Path.Combine(dir, h)).FirstOrDefault(Directory.Exists);
                    if (savesSub != null || SaveHints.Any(h => rel.Contains(h))) score += 15;
                    Add(savesSub ?? dir, $"Folder name matches \"{string.Join(" ", tokens)}\"", score);
                }
        }

        // 4. Inside the game's own folder
        var gameDir = Path.GetDirectoryName(exePath)!;
        foreach (var dir in SafeDirs(gameDir, 2))
        {
            var n = Path.GetFileName(dir).ToLowerInvariant();
            if (SaveHints.Contains(n)) Add(dir, "Save folder inside the game folder", 40);
        }

        return results.Values.OrderByDescending(c => c.Score).ThenByDescending(c => c.LastChange).Take(6).ToList();
    }

    private static (int Count, DateTime Last) Stats(string dir)
    {
        int count = 0; DateTime last = DateTime.MinValue;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                count++;
                var t = File.GetLastWriteTimeUtc(f);
                if (t > last) last = t;
                if (count > 5000) break; // not a save folder
            }
        }
        catch { }
        return (count > 5000 ? 0 : count, last);
    }

    private static IEnumerable<string> SafeDirs(string root, int depth)
    {
        if (!Directory.Exists(root) || depth <= 0) yield break;
        string[] subs;
        try { subs = Directory.GetDirectories(root); } catch { yield break; }
        foreach (var s in subs)
        {
            yield return s;
            foreach (var d in SafeDirs(s, depth - 1)) yield return d;
        }
    }

    private static IEnumerable<string> SteamUserDataFolders(string exePath)
    {
        string? steam = null;
        try { steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string; } catch { }
        if (steam == null) yield break;
        steam = steam.Replace('/', '\\');

        var appId = FindSteamAppId(exePath);
        if (appId == null) yield break;
        var userdata = Path.Combine(steam, "userdata");
        if (!Directory.Exists(userdata)) yield break;
        foreach (var user in Directory.GetDirectories(userdata))
        {
            var p = Path.Combine(user, appId, "remote");
            if (Directory.Exists(p)) yield return p;
        }
    }

    private static string? FindSteamAppId(string exePath)
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(exePath)!);
        // steam_appid.txt next to the exe or a parent
        for (var d = dir; d != null; d = d.Parent)
        {
            var f = Path.Combine(d.FullName, "steam_appid.txt");
            if (File.Exists(f)) return File.ReadAllText(f).Trim();
            if (d.Parent?.Name.Equals("common", StringComparison.OrdinalIgnoreCase) == true)
            {
                // ...\steamapps\common\<GameDir>  -> appmanifest_<id>.acf with "installdir" "<GameDir>"
                var steamapps = d.Parent.Parent;
                if (steamapps == null) return null;
                foreach (var acf in steamapps.GetFiles("appmanifest_*.acf"))
                {
                    try
                    {
                        var text = File.ReadAllText(acf.FullName);
                        if (Regex.IsMatch(text, $"\"installdir\"\\s+\"{Regex.Escape(d.Name)}\"", RegexOptions.IgnoreCase))
                            return Regex.Match(acf.Name, @"\d+").Value;
                    }
                    catch { }
                }
                return null;
            }
        }
        return null;
    }
}

/// <summary>
/// "Find by playing": while the game runs, notes which folders get written to in the usual save places.
/// Only active during this step.
/// </summary>
public sealed class SaveWatcher : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly Dictionary<string, (int Count, DateTime Last)> _hits = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    private static readonly string[] Noise =
    {
        @"\temp\", @"\microsoft\", @"\google\", @"\mozilla\", @"\packages\", @"\gamyncs\", @"\crashdumps\",
        @"\d3dscache\", @"\nvidia", @"\amd\", @"\cache", @"\logs\", @"\shadercache", @"\discord", @"\steam\htmlcache",
        @"\onedrive\", @"\code\", @"\claude", @"\electron", @"\squirreltemp", @"\windows\", @"\intel\", @"\pip\",
    };

    public SaveWatcher(string gameDir)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            KnownFolders.SavedGames,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            KnownFolders.LocalLow,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            gameDir,
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var r in roots)
        {
            try
            {
                var w = new FileSystemWatcher(r)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    InternalBufferSize = 64 * 1024,
                };
                w.Changed += OnEvent; w.Created += OnEvent; w.Renamed += OnEvent;
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) { Log.Write($"Watcher on {r} failed: {ex.Message}"); }
        }
    }

    private void OnEvent(object sender, FileSystemEventArgs e)
    {
        var p = e.FullPath;
        var lower = p.ToLowerInvariant();
        if (Noise.Any(lower.Contains)) return;
        if (lower.EndsWith(".log") || lower.EndsWith(".tmp") || lower.EndsWith(".lock")) return;
        if (Directory.Exists(p)) return;
        var dir = Path.GetDirectoryName(p);
        if (dir == null) return;
        lock (_gate)
        {
            _hits.TryGetValue(dir, out var h);
            _hits[dir] = (h.Count + 1, DateTime.UtcNow);
        }
    }

    public List<SaveCandidate> Results()
    {
        lock (_gate)
        {
            return _hits
                .Where(kv => Directory.Exists(kv.Key))
                .Select(kv =>
                {
                    var name = kv.Key.ToLowerInvariant();
                    int score = Math.Min(kv.Value.Count, 20) + (name.Contains("save") ? 30 : 0) + (name.Contains("profile") ? 10 : 0);
                    return new SaveCandidate(kv.Key, $"Changed {kv.Value.Count} time(s) while you played", score,
                        Directory.EnumerateFiles(kv.Key).Count(), kv.Value.Last);
                })
                .OrderByDescending(c => c.Score)
                .Take(8)
                .ToList();
        }
    }

    public void Dispose()
    {
        foreach (var w in _watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
        _watchers.Clear();
    }
}

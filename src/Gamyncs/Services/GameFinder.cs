using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Gamyncs.Services;

/// <summary>Looks for a game's exe in common install folders (for games added on another PC).</summary>
public static class GameFinder
{
    public static string? FindExe(string exeFileName)
    {
        if (string.IsNullOrEmpty(exeFileName)) return null;
        foreach (var root in Roots())
        {
            var hit = Search(root, exeFileName, 4);
            if (hit != null) return hit;
        }
        return null;
    }

    private static IEnumerable<string> Roots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> All()
        {
            foreach (var lib in SteamLibraries()) yield return Path.Combine(lib, "steamapps", "common");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Rockstar Games");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GOG Galaxy", "Games");
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                yield return Path.Combine(d.RootDirectory.FullName, "Games");
                yield return Path.Combine(d.RootDirectory.FullName, "SteamLibrary", "steamapps", "common");
                yield return Path.Combine(d.RootDirectory.FullName, "Epic Games");
                yield return Path.Combine(d.RootDirectory.FullName, "GOG Games");
            }
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        }
        foreach (var r in All())
            if (Directory.Exists(r) && seen.Add(r)) yield return r;
    }

    private static IEnumerable<string> SteamLibraries()
    {
        string? steam = null;
        try { steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string; } catch { }
        if (steam == null) yield break;
        steam = steam.Replace('/', '\\');
        yield return steam;
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        string text;
        try { text = File.ReadAllText(vdf); } catch { yield break; }
        foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            yield return m.Groups[1].Value.Replace(@"\\", @"\");
    }

    private static string? Search(string dir, string file, int depth)
    {
        try
        {
            var direct = Path.Combine(dir, file);
            if (File.Exists(direct)) return direct;
            if (depth <= 0) return null;
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith('.') || name.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Common Files", StringComparison.OrdinalIgnoreCase)) continue;
                var hit = Search(sub, file, depth - 1);
                if (hit != null) return hit;
            }
        }
        catch { }
        return null;
    }
}

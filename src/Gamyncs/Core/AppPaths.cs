namespace Gamyncs.Core;

public static class AppPaths
{
    /// <summary>Data folder. GAMYNCS_DATA_DIR overrides it (used by the smoke tests).</summary>
    /// Always exists: on a fresh PC nothing has been saved yet, and the first write may be the sign-in token.
    public static string Root { get; } = Ensure(Environment.GetEnvironmentVariable("GAMYNCS_DATA_DIR") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gamyncs"));

    public static string ConfigFile => Path.Combine(Root, "config.json");
    public static string TokenFile => Path.Combine(Root, "google.token");
    public static string LogFile => Path.Combine(Root, "gamyncs.log");

    public static string GameDir(string gameId) => Ensure(Path.Combine(Root, "games", gameId));
    public static string ManifestFile(string gameId) => Path.Combine(GameDir(gameId), "manifest.json");
    public static string IconFile(string gameId) => Path.Combine(GameDir(gameId), "icon.png");
    public static string SlotsDir(string gameId) => Ensure(Path.Combine(GameDir(gameId), "slots"));
    public static string SlotZip(string gameId, string slotId) => Path.Combine(SlotsDir(gameId), slotId + ".zip");

    /// <summary>Safety copies taken before any overwrite of the live save folder.</summary>
    public static string SafetyDir(string gameId) => Ensure(Path.Combine(GameDir(gameId), "safety"));

    public static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Gamyncs.exe");
}

/// <summary>Turns absolute save paths into portable ones (and back) so other PCs can find them.</summary>
public static class PathTemplates
{
    private static (string Token, string Path)[] Roots() => new[]
    {
        ("%SAVEDGAMES%", KnownFolders.SavedGames),
        ("%DOCUMENTS%", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
        ("%LOCALAPPDATALOW%", KnownFolders.LocalLow),
        ("%LOCALAPPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
        ("%APPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
        ("%PUBLICDOCUMENTS%", Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments)),
        ("%PROGRAMDATA%", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)),
        ("%USERPROFILE%", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
    };

    public static string ToTemplate(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var full = Path.GetFullPath(path).TrimEnd('\\');
        foreach (var (token, root) in Roots())
        {
            if (string.IsNullOrEmpty(root)) continue;
            var r = root.TrimEnd('\\');
            if (full.Equals(r, StringComparison.OrdinalIgnoreCase)) return token;
            if (full.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))
                return token + full[r.Length..];
        }
        return full; // absolute (e.g. inside the game folder) - only valid if same layout
    }

    public static string FromTemplate(string template)
    {
        if (string.IsNullOrEmpty(template)) return "";
        foreach (var (token, root) in Roots())
            if (template.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                return root + template[token.Length..];
        return template;
    }
}

public static class KnownFolders
{
    public static string SavedGames => Get(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games"));

    public static string LocalLow => Get(new Guid("A520A1A4-1780-4FF6-BD18-167343C5AF16"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow"));

    private static string Get(Guid id, string fallback)
    {
        try
        {
            if (Native.SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) == 0 && !string.IsNullOrEmpty(p))
                return p;
        }
        catch { }
        return fallback;
    }
}


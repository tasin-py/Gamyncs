using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gamyncs.Core;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T? Deserialize<T>(string text) => JsonSerializer.Deserialize<T>(text, Options);

    public static T Load<T>(string file) where T : new()
    {
        try
        {
            if (File.Exists(file)) return Deserialize<T>(File.ReadAllText(file)) ?? new T();
        }
        catch (Exception ex)
        {
            Log.Write($"Could not read {file}: {ex.Message}");
            // keep the broken file for inspection instead of silently losing it
            try { File.Copy(file, file + ".broken", true); } catch { }
        }
        return new T();
    }

    /// <summary>Writes via a temp file + replace so a crash never leaves a half-written file.</summary>
    public static void Save<T>(string file, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, Serialize(value));
        if (File.Exists(file)) File.Replace(tmp, file, null);
        else File.Move(tmp, file);
    }
}

public static class Log
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.Root);
                var fi = new FileInfo(AppPaths.LogFile);
                if (fi.Exists && fi.Length > 512 * 1024)
                    File.Move(AppPaths.LogFile, AppPaths.LogFile + ".old", true);
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

/// <summary>Holds the device config. All access goes through here.</summary>
public static class Config
{
    private static AppConfig? _current;
    public static AppConfig Current => _current ??= LoadUpgraded();

    public static void Save() => Json.Save(AppPaths.ConfigFile, Current);

    public static void Reload() => _current = LoadUpgraded();

    private static AppConfig LoadUpgraded()
    {
        var cfg = Json.Load<AppConfig>(AppPaths.ConfigFile);
        if (cfg.ConfigVersion < 2)
        {
            // 0.1.0 test builds used a 5 s countdown and started with Windows off; the defaults are now
            // 8 s, Start with Windows on and Close to tray on.
            if (cfg.CountdownSeconds == 5) cfg.CountdownSeconds = 8;
            cfg.StartWithWindows = true;
            cfg.CloseToTray = true;
            cfg.ApplyAutostart = true;
            cfg.ConfigVersion = 2;
            if (File.Exists(AppPaths.ConfigFile)) Json.Save(AppPaths.ConfigFile, cfg);
        }
        return cfg;
    }

    public static GameEntry? Game(string id) => Current.Games.FirstOrDefault(g => g.Id == id);
}

public static class Fmt
{
    public static string Date(DateTime utc) => utc.ToLocalTime().ToString("dd MMM yyyy, HH:mm");

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024.0:0.#} MB",
        _ => $"{bytes / 1024.0 / 1024.0 / 1024.0:0.##} GB",
    };
}

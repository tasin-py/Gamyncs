using System.Text.Json.Serialization;

namespace Gamyncs.Core;

public enum SlotKind { Auto, Manual }

/// <summary>A game the user added to the launcher.</summary>
public sealed class GameEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";

    /// <summary>Local exe path (per device; not synced).</summary>
    public string ExePath { get; set; } = "";
    public string Arguments { get; set; } = "";

    /// <summary>Local save folder (per device).</summary>
    public string SaveDir { get; set; } = "";

    /// <summary>Portable save folder with tokens like %DOCUMENTS%, synced to other devices.</summary>
    public string SaveDirTemplate { get; set; } = "";

    /// <summary>Exe file name, used to help find the game on other devices.</summary>
    public string ExeFileName { get; set; } = "";

    /// <summary>Show the save picker even when there is no conflict.</summary>
    public bool AskBeforeLaunch { get; set; } = true;

    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>When the game was last started from Gamyncs on this PC.</summary>
    public DateTime? LastPlayedUtc { get; set; }

    [JsonIgnore] public bool IsLocated => !string.IsNullOrEmpty(ExePath) && File.Exists(ExePath);
    [JsonIgnore] public bool HasSaveDir => !string.IsNullOrEmpty(SaveDir);
}

/// <summary>One stored copy of a game's whole save folder.</summary>
public sealed class SaveSlot
{
    public string Id { get; set; } = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
    public SlotKind Kind { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string DeviceName { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Hash { get; set; } = "";
    public string Label { get; set; } = "";
    public int FileCount { get; set; }

    /// <summary>Drive file id of the zip, once uploaded.</summary>
    public string? CloudFileId { get; set; }

    [JsonIgnore] public string FileName => Id + ".zip";
}

/// <summary>Per-game slot list. Stored locally and mirrored to the cloud.</summary>
public sealed class GameManifest
{
    public string GameId { get; set; } = "";
    public List<SaveSlot> Slots { get; set; } = new();

    /// <summary>Ids of slots deleted anywhere, so deletes propagate between devices.</summary>
    public List<string> DeletedIds { get; set; } = new();

    public PlayLock? Lock { get; set; }

    /// <summary>Local changes not yet sent to the cloud.</summary>
    public bool Dirty { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class PlayLock
{
    public string DeviceId { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public DateTime SinceUtc { get; set; }
}

/// <summary>Synced list of games (no device-specific paths).</summary>
public sealed class CloudLibrary
{
    public List<CloudGame> Games { get; set; } = new();
    public List<string> RemovedIds { get; set; } = new();
}

public sealed class CloudGame
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SaveDirTemplate { get; set; } = "";
    public string ExeFileName { get; set; } = "";
    public DateTime AddedUtc { get; set; }
}

/// <summary>Device-local settings and state.</summary>
public sealed class AppConfig
{
    public string DeviceId { get; set; } = Guid.NewGuid().ToString("N");
    public string DeviceName { get; set; } = Environment.MachineName;
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Closing the main window keeps Gamyncs running in the system tray.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Set by a config upgrade: write StartWithWindows to the registry on the next normal start.</summary>
    public bool ApplyAutostart { get; set; }

    [JsonIgnore] public bool ShowsTrayIcon => StartWithWindows || CloseToTray;
    public List<GameEntry> Games { get; set; } = new();

    /// <summary>Hash of each game's save folder at the last successful sync.</summary>
    public Dictionary<string, string> LastSyncedHash { get; set; } = new();

    public string? GoogleEmail { get; set; }
    public int CountdownSeconds { get; set; } = 8;

    /// <summary>Library order: Manual (drag and drop), Name, LastPlayed or LastSynced.</summary>
    public string SortMode { get; set; } = "Name";

    /// <summary>Game ids in the order the user dragged them into (Manual sort).</summary>
    public List<string> ManualOrder { get; set; } = new();

    /// <summary>Library view: Tiles (icon, name and status), List, Icons (icon with name) or IconsOnly.</summary>
    public string ViewMode { get; set; } = "Tiles";

    /// <summary>Size of the games in the library: Small, Medium, Large or Huge.</summary>
    public string TileSize { get; set; } = "Medium";

    /// <summary>Bumped when shortcut icons need re-creating (1 = shortcuts use the game's own icon).</summary>
    public int ShortcutIconsVersion { get; set; }

    /// <summary>Colour theme: Classic, Light, Dark, Black or Midnight.</summary>
    public string Theme { get; set; } = "Classic";

    /// <summary>Settings format version, for one-time upgrades of older configs.</summary>
    public int ConfigVersion { get; set; }
}


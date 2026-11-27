using Gamyncs.Core;

namespace Gamyncs.Services;

public sealed class ManualSlotsFullException : Exception
{
    public ManualSlotsFullException() : base("All 7 manual save slots are in use.") { }
}

/// <summary>Local management of auto/manual save slots for one game.</summary>
public static class SlotService
{
    public const int MaxAuto = 7;
    public const int MaxManual = 7;
    private const int MaxSafetyCopies = 5;
    private const int MaxDeletedIds = 300;

    public static GameManifest Load(string gameId)
    {
        var m = Json.Load<GameManifest>(AppPaths.ManifestFile(gameId));
        m.GameId = gameId;
        return m;
    }

    public static void Save(GameManifest m, bool dirty = true)
    {
        m.UpdatedUtc = DateTime.UtcNow;
        m.Dirty = dirty;
        if (m.DeletedIds.Count > MaxDeletedIds) m.DeletedIds = m.DeletedIds.TakeLast(MaxDeletedIds).ToList();
        Json.Save(AppPaths.ManifestFile(m.GameId), m);
    }

    public static List<SaveSlot> Autos(GameManifest m) =>
        m.Slots.Where(s => s.Kind == SlotKind.Auto).OrderByDescending(s => s.CreatedUtc).ToList();

    public static List<SaveSlot> Manuals(GameManifest m) =>
        m.Slots.Where(s => s.Kind == SlotKind.Manual).OrderByDescending(s => s.CreatedUtc).ToList();

    public static bool HasLocalZip(string gameId, SaveSlot s) => File.Exists(AppPaths.SlotZip(gameId, s.Id));

    /// <summary>Zips the current save folder into a new slot.</summary>
    public static SaveSlot Capture(GameEntry game, SlotKind kind, string label = "", string? replaceManualId = null,
        DateTime? createdUtc = null)
    {
        if (!Directory.Exists(game.SaveDir) || !Directory.EnumerateFileSystemEntries(game.SaveDir).Any())
            throw new InvalidOperationException("The save folder is empty or missing, so there is nothing to save.");

        var m = Load(game.Id);
        if (kind == SlotKind.Manual)
        {
            if (replaceManualId != null) RemoveSlot(m, replaceManualId);
            else if (Manuals(m).Count >= MaxManual) throw new ManualSlotsFullException();
        }

        var cfg = Config.Current;
        var slot = new SaveSlot
        {
            Kind = kind,
            CreatedUtc = createdUtc ?? DateTime.UtcNow,
            DeviceId = cfg.DeviceId,
            DeviceName = cfg.DeviceName,
            Label = label,
            Hash = SaveArchiver.HashFolder(game.SaveDir),
        };
        (slot.SizeBytes, slot.FileCount) = SaveArchiver.Measure(game.SaveDir);
        SaveArchiver.Zip(game.SaveDir, AppPaths.SlotZip(game.Id, slot.Id));

        m.Slots.Add(slot);
        if (kind == SlotKind.Auto) TrimAutos(m);
        Save(m);
        Log.Write($"[{game.Name}] new {kind} save {slot.Id} ({Fmt.Size(slot.SizeBytes)})");
        return slot;
    }

    /// <summary>
    /// For "Sync now" and "Refresh": stores the save folder as an autosave when it changed since the last sync,
    /// so progress from playing a game outside Gamyncs (Steam, a desktop icon...) reaches the cloud too.
    /// The autosave is dated when the game last wrote its files, so older progress never looks newer than it is.
    /// Returns the folder's fingerprint (for LastSyncedHash) and the new slot, if one was made.
    /// </summary>
    public static (string Hash, SaveSlot? Slot) CaptureIfChanged(GameEntry game, string? baseHash)
    {
        if (!game.IsLocated || !game.HasSaveDir || GameProcess.IsRunning(game)) return ("", null);
        var hash = SaveArchiver.HashFolder(game.SaveDir);
        if (hash == "" || hash == baseHash) return (hash, null);
        if (Load(game.Id).Slots.Any(s => s.Hash == hash)) return (hash, null); // already stored
        var slot = Capture(game, SlotKind.Auto, "Saved by Sync", createdUtc: SaveArchiver.LatestWriteUtc(game.SaveDir));
        return (hash, slot);
    }

    /// <summary>After this PC is renamed: shows the new name on its saves (on every PC, once synced).</summary>
    public static void RenameDevice(string deviceId, string name)
    {
        foreach (var g in Config.Current.Games)
        {
            var m = Load(g.Id);
            var mine = m.Slots.Where(s => s.DeviceId == deviceId && s.DeviceName != name).ToList();
            bool lockMine = m.Lock != null && m.Lock.DeviceId == deviceId && m.Lock.DeviceName != name;
            if (mine.Count == 0 && !lockMine) continue;
            foreach (var s in mine) s.DeviceName = name;
            if (lockMine) m.Lock!.DeviceName = name;
            Save(m);
        }
    }

    /// <summary>Keeps only the newest 7 autosaves; the oldest are removed.</summary>
    public static void TrimAutos(GameManifest m)
    {
        foreach (var old in Autos(m).Skip(MaxAuto).ToList()) RemoveSlot(m, old.Id);
    }

    /// <summary>Copies a slot into the manual list (the original autosave stays).</summary>
    public static SaveSlot CopyToManual(string gameId, SaveSlot source, string? replaceManualId = null)
    {
        var m = Load(gameId);
        if (replaceManualId != null) RemoveSlot(m, replaceManualId);
        else if (Manuals(m).Count >= MaxManual) throw new ManualSlotsFullException();

        var copy = new SaveSlot
        {
            Kind = SlotKind.Manual,
            CreatedUtc = source.CreatedUtc,
            DeviceId = source.DeviceId,
            DeviceName = source.DeviceName,
            SizeBytes = source.SizeBytes,
            FileCount = source.FileCount,
            Hash = source.Hash,
            Label = source.Label,
        };
        File.Copy(AppPaths.SlotZip(gameId, source.Id), AppPaths.SlotZip(gameId, copy.Id), true);
        m.Slots.Add(copy);
        Save(m);
        return copy;
    }

    public static void Delete(string gameId, string slotId)
    {
        var m = Load(gameId);
        RemoveSlot(m, slotId);
        Save(m);
    }

    public static void Rename(string gameId, string slotId, string label)
    {
        var m = Load(gameId);
        var s = m.Slots.FirstOrDefault(x => x.Id == slotId);
        if (s == null) return;
        s.Label = label.Trim();
        Save(m);
    }

    private static void RemoveSlot(GameManifest m, string slotId)
    {
        m.Slots.RemoveAll(s => s.Id == slotId);
        if (!m.DeletedIds.Contains(slotId)) m.DeletedIds.Add(slotId);
        try { File.Delete(AppPaths.SlotZip(m.GameId, slotId)); } catch { }
    }

    /// <summary>
    /// Puts a slot back into the live save folder. A safety copy of the current files is taken first.
    /// The zip must already be local (see Sync.EnsureLocalAsync).
    /// </summary>
    public static void Restore(GameEntry game, SaveSlot slot)
    {
        var zip = AppPaths.SlotZip(game.Id, slot.Id);
        if (!File.Exists(zip)) throw new FileNotFoundException("This save has not been downloaded yet.");
        if (GameProcess.IsRunning(game))
            throw new InvalidOperationException($"{game.Name} is running. Close the game before loading a save.");

        TakeSafetyCopy(game);
        SaveArchiver.RestoreZip(zip, game.SaveDir, slot.Hash);
        Config.Current.LastSyncedHash[game.Id] = slot.Hash;
        Config.Save();
        Log.Write($"[{game.Name}] loaded save {slot.Id}");
    }

    /// <summary>Zips the live save folder into the safety folder (last 5 kept).</summary>
    public static void TakeSafetyCopy(GameEntry game)
    {
        try
        {
            if (!Directory.Exists(game.SaveDir) || !Directory.EnumerateFileSystemEntries(game.SaveDir).Any()) return;
            var dir = AppPaths.SafetyDir(game.Id);
            SaveArchiver.Zip(game.SaveDir, Path.Combine(dir, $"before-load-{DateTime.Now:yyyyMMdd-HHmmss}.zip"));
            foreach (var f in new DirectoryInfo(dir).GetFiles("*.zip").OrderByDescending(f => f.CreationTimeUtc).Skip(MaxSafetyCopies))
                f.Delete();
        }
        catch (Exception ex)
        {
            // Never overwrite without a safety copy.
            throw new InvalidOperationException("Could not take a safety copy of your current save, so nothing was changed. " + ex.Message, ex);
        }
    }
}


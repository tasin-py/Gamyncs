using Gamyncs.Core;

namespace Gamyncs.Services;

/// <summary>
/// Keeps local slots, game list and icons in step with the Gamyncs folder in Google Drive.
/// Drive layout:
///   Gamyncs/library.json                       the game list
///   Gamyncs/{Game name}/saves.json             the game's save list
///   Gamyncs/{Game name}/icon.png
///   Gamyncs/{Game name}/Autosave 2026-11-27 11.15 (PC name).zip
///   Gamyncs/{Game name}/Manual save 2026-11-27 11.20 (PC name).zip
/// Folders and saves are found by hidden tags (game id / save id), never by their names.
/// </summary>
public static class Sync
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static GoogleDrive Drive => GoogleDrive.Instance;

    public static bool Enabled => GoogleDrive.IsConfigured && Drive.IsSignedIn;

    private const string LibraryFile = "library.json";
    private const string ManifestFile = "saves.json";
    private const string IconFile = "icon.png";

    internal static string SlotFileName(SaveSlot s) =>
        $"{(s.Kind == SlotKind.Auto ? "Autosave" : "Manual save")} {s.CreatedUtc.ToLocalTime():yyyy-MM-dd HH.mm} " +
        $"({GoogleDrive.FolderSafe(string.IsNullOrWhiteSpace(s.DeviceName) ? "PC" : s.DeviceName)}).zip";

    private static string GameName(string gameId) => Config.Game(gameId)?.Name ?? "Game";

    private static Dictionary<string, string> SlotTags(string gameId, string slotId) =>
        new() { [GoogleDrive.GameKey] = gameId, [GoogleDrive.SlotKey] = slotId };

    /// <summary>Syncs one game's slots. Returns the merged manifest (local copy if offline).</summary>
    public static async Task<GameManifest> SyncGameAsync(string gameId, CancellationToken ct = default,
        Action<GameManifest>? editLock = null)
    {
        if (!Enabled) return SlotService.Load(gameId);
        await Gate.WaitAsync(ct);
        try
        {
            var folder = await Drive.GameFolderIdAsync(gameId, GameName(gameId), ct);
            var items = await Drive.ListAsync(folder, ct);
            var ids = items.Select(i => i.Id).ToHashSet();
            var slotFiles = items.Where(i => i.SlotId != null).GroupBy(i => i.SlotId!).ToDictionary(g => g.Key, g => g.First().Id);
            var manifestId = items.FirstOrDefault(i => i.Name == ManifestFile)?.Id;

            var local = SlotService.Load(gameId);
            GameManifest cloud = new() { GameId = gameId };
            if (manifestId != null)
                cloud = Json.Deserialize<GameManifest>(await Drive.DownloadTextAsync(manifestId, ct)) ?? cloud;

            var merged = Merge(local, cloud);
            editLock?.Invoke(merged);

            // upload saves that are only on this PC
            foreach (var s in merged.Slots.Where(s => s.CloudFileId == null || !ids.Contains(s.CloudFileId)).ToList())
            {
                if (slotFiles.TryGetValue(s.Id, out var existing)) { s.CloudFileId = existing; continue; }
                var zip = AppPaths.SlotZip(gameId, s.Id);
                if (!File.Exists(zip)) { s.CloudFileId = null; continue; } // nowhere to get it from
                s.CloudFileId = await Drive.UploadFileAsync(SlotFileName(s), zip, "application/zip", null, folder, SlotTags(gameId, s.Id), ct);
            }
            // drop saves that exist nowhere (no local zip, no cloud file)
            merged.Slots.RemoveAll(s => s.CloudFileId == null && !File.Exists(AppPaths.SlotZip(gameId, s.Id)));

            // delete removed saves from Drive and this PC
            foreach (var id in merged.DeletedIds)
            {
                if (slotFiles.TryGetValue(id, out var fid)) await Drive.DeleteAsync(fid, ct);
                try { File.Delete(AppPaths.SlotZip(gameId, id)); } catch { }
            }

            merged.Dirty = false;
            merged.UpdatedUtc = DateTime.UtcNow;
            await Drive.UploadTextAsync(ManifestFile, Json.Serialize(merged), manifestId, folder, ct);
            SlotService.Save(merged, dirty: false);
            return merged;
        }
        finally { Gate.Release(); }
    }
    internal static GameManifest Merge(GameManifest local, GameManifest cloud)
    {
        var newer = local.UpdatedUtc >= cloud.UpdatedUtc ? local : cloud;
        var older = ReferenceEquals(newer, local) ? cloud : local;
        var deleted = local.DeletedIds.Union(cloud.DeletedIds).ToList();
        var byId = new Dictionary<string, SaveSlot>();
        foreach (var s in older.Slots.Concat(newer.Slots)) // newer wins for labels
        {
            if (deleted.Contains(s.Id)) continue;
            if (byId.TryGetValue(s.Id, out var prev)) s.CloudFileId ??= prev.CloudFileId;
            byId[s.Id] = s;
        }
        var m = new GameManifest
        {
            GameId = local.GameId,
            Slots = byId.Values.ToList(),
            DeletedIds = deleted,
            Lock = cloud.Lock,
        };
        SlotService.TrimAutos(m);
        // a manual slot list can briefly exceed 7 if two PCs added at once: keep newest 7
        foreach (var extra in SlotService.Manuals(m).Skip(SlotService.MaxManual).ToList())
        {
            m.Slots.Remove(extra);
            m.DeletedIds.Add(extra.Id);
        }
        return m;
    }

    /// <summary>Makes sure a slot's zip is on this PC (downloads it if needed).</summary>
    public static async Task EnsureLocalAsync(string gameId, SaveSlot slot, CancellationToken ct = default)
    {
        var zip = AppPaths.SlotZip(gameId, slot.Id);
        if (File.Exists(zip)) return;
        if (!Enabled) throw new InvalidOperationException("This save is only in the cloud. Sign in to Google to download it.");
        var id = slot.CloudFileId;
        if (id == null)
        {
            var folder = await Drive.FindGameFolderAsync(gameId, ct);
            if (folder != null) id = (await Drive.ListAsync(folder, ct)).FirstOrDefault(i => i.SlotId == slot.Id)?.Id;
        }
        if (id == null) throw new FileNotFoundException("This save could not be found in Google Drive.");
        await Drive.DownloadToFileAsync(id, zip, ct);
    }

    public static Task SetLockAsync(string gameId, bool locked, CancellationToken ct = default) =>
        SyncGameAsync(gameId, ct, m =>
        {
            var cfg = Config.Current;
            if (locked) m.Lock = new PlayLock { DeviceId = cfg.DeviceId, DeviceName = cfg.DeviceName, SinceUtc = DateTime.UtcNow };
            else if (m.Lock?.DeviceId == cfg.DeviceId) m.Lock = null;
        });

    /// <summary>Syncs the game list and icons. New games from other PCs appear as "Locate game".</summary>
    public static async Task SyncLibraryAsync(CancellationToken ct = default)
    {
        if (!Enabled) return;
        await Gate.WaitAsync(ct);
        try
        {
            var cfg = Config.Current;
            var root = await Drive.FolderIdAsync(ct);
            var rootItems = await Drive.ListAsync(root, ct);
            var libId = rootItems.FirstOrDefault(i => i.Name == LibraryFile)?.Id;
            var lib = new CloudLibrary();
            if (libId != null) lib = Json.Deserialize<CloudLibrary>(await Drive.DownloadTextAsync(libId, ct)) ?? lib;

            await MoveOldFlatFilesAsync(root, rootItems, lib, ct);

            // games removed on another PC
            cfg.Games.RemoveAll(g => lib.RemovedIds.Contains(g.Id));

            // add/refresh cloud entries from local games (also creates/renames each game's folder)
            foreach (var g in cfg.Games)
            {
                var c = lib.Games.FirstOrDefault(x => x.Id == g.Id);
                if (c == null) lib.Games.Add(c = new CloudGame { Id = g.Id, AddedUtc = g.AddedUtc });
                c.Name = g.Name;
                if (!string.IsNullOrEmpty(g.SaveDirTemplate)) c.SaveDirTemplate = g.SaveDirTemplate;
                if (!string.IsNullOrEmpty(g.ExeFileName)) c.ExeFileName = g.ExeFileName;

                var folder = await Drive.GameFolderIdAsync(g.Id, g.Name, ct);
                var icon = AppPaths.IconFile(g.Id);
                if (File.Exists(icon) && (await Drive.ListAsync(folder, ct)).All(i => i.Name != IconFile))
                    await Drive.UploadFileAsync(IconFile, icon, "image/png", null, folder, null, ct);
            }

            // games added on another PC
            foreach (var c in lib.Games.Where(c => cfg.Games.All(g => g.Id != c.Id)).ToList())
            {
                var g = new GameEntry
                {
                    Id = c.Id, Name = c.Name, SaveDirTemplate = c.SaveDirTemplate, ExeFileName = c.ExeFileName,
                    SaveDir = PathTemplates.FromTemplate(c.SaveDirTemplate), AddedUtc = c.AddedUtc,
                };
                cfg.Games.Add(g);
                var folder = await Drive.FindGameFolderAsync(c.Id, ct);
                var iconId = folder == null ? null : (await Drive.ListAsync(folder, ct)).FirstOrDefault(i => i.Name == IconFile)?.Id;
                if (iconId != null)
                    try { await Drive.DownloadToFileAsync(iconId, AppPaths.IconFile(c.Id), ct); } catch { }
            }

            Config.Save();
            await Drive.UploadTextAsync(LibraryFile, Json.Serialize(lib), libId, root, ct);
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Version 0.1.0 test builds put every file loose in the Gamyncs folder
    /// ({gameId}.manifest.json, {gameId}.icon.png, {gameId}.{slotId}.zip). Move them into the game's folder.
    /// </summary>
    private static async Task MoveOldFlatFilesAsync(string root, List<DriveItem> rootItems, CloudLibrary lib, CancellationToken ct)
    {
        var gameIds = lib.Games.Select(g => g.Id).Union(Config.Current.Games.Select(g => g.Id)).ToList();
        foreach (var gameId in gameIds)
        {
            var old = rootItems.Where(i => i.Name.StartsWith(gameId + ".", StringComparison.Ordinal)).ToList();
            if (old.Count == 0) continue;

            var name = Config.Game(gameId)?.Name ?? lib.Games.FirstOrDefault(g => g.Id == gameId)?.Name ?? "Game";
            var folder = await Drive.GameFolderIdAsync(gameId, name, ct);
            var inFolder = await Drive.ListAsync(folder, ct);

            var oldManifest = old.FirstOrDefault(i => i.Name == gameId + ".manifest.json");
            GameManifest? slots = null;
            if (oldManifest != null)
                try { slots = Json.Deserialize<GameManifest>(await Drive.DownloadTextAsync(oldManifest.Id, ct)); } catch { }
            var localSlots = SlotService.Load(gameId);

            foreach (var item in old)
            {
                var rest = item.Name[(gameId.Length + 1)..];
                string newName;
                Dictionary<string, string>? tags = null;
                if (rest == "manifest.json") newName = ManifestFile;
                else if (rest == "icon.png") newName = IconFile;
                else if (rest.EndsWith(".zip", StringComparison.Ordinal))
                {
                    var slotId = rest[..^4];
                    var slot = slots?.Slots.FirstOrDefault(s => s.Id == slotId) ?? localSlots.Slots.FirstOrDefault(s => s.Id == slotId);
                    newName = slot != null ? SlotFileName(slot) : $"Save {slotId}.zip";
                    tags = SlotTags(gameId, slotId);
                }
                else continue;

                // already there (e.g. moved by another PC): the old loose copy is no longer needed
                if (tags == null && inFolder.Any(i => i.Name == newName)) { await Drive.TrashAsync(item.Id, ct); continue; }

                var meta = new System.Text.Json.Nodes.JsonObject { ["name"] = newName };
                if (tags != null)
                {
                    var o = new System.Text.Json.Nodes.JsonObject();
                    foreach (var (k, v) in tags) o[k] = v;
                    meta["appProperties"] = o;
                }
                await Drive.UpdateMetadataAsync(item.Id, meta, folder, root, ct);
            }
            Log.Write($"[{name}] moved {old.Count} file(s) into its own Drive folder");
        }
    }

    /// <summary>Removes a game everywhere. Its Drive folder goes to the Drive trash (restorable for 30 days).</summary>
    public static async Task RemoveGameAsync(string gameId, CancellationToken ct = default)
    {
        if (!Enabled) return;
        await Gate.WaitAsync(ct);
        try
        {
            var root = await Drive.FolderIdAsync(ct);
            var libId = (await Drive.ListAsync(root, ct)).FirstOrDefault(i => i.Name == LibraryFile)?.Id;
            var lib = libId != null ? Json.Deserialize<CloudLibrary>(await Drive.DownloadTextAsync(libId, ct)) ?? new() : new CloudLibrary();
            lib.Games.RemoveAll(g => g.Id == gameId);
            if (!lib.RemovedIds.Contains(gameId)) lib.RemovedIds.Add(gameId);
            await Drive.UploadTextAsync(LibraryFile, Json.Serialize(lib), libId, root, ct);
            var folder = await Drive.FindGameFolderAsync(gameId, ct);
            if (folder != null) await Drive.TrashAsync(folder, ct);
            Drive.ForgetGameFolder(gameId);
        }
        finally { Gate.Release(); }
    }
    /// <summary>Uploads anything still waiting (e.g. saves made while offline).</summary>
    public static async Task<int> PushPendingAsync(CancellationToken ct = default)
    {
        if (!Enabled) return 0;
        int synced = 0;
        foreach (var g in Config.Current.Games.ToList())
        {
            var m = SlotService.Load(g.Id);
            if (m.Dirty || m.Slots.Any(s => s.CloudFileId == null))
            {
                await SyncGameAsync(g.Id, ct);
                synced++;
            }
        }
        return synced;
    }

    /// <summary>Syncs every game's save list both ways (also picks up saves made on other PCs).</summary>
    public static async Task SyncGamesAsync(IEnumerable<string> gameIds, CancellationToken ct = default)
    {
        if (!Enabled) return;
        foreach (var id in gameIds.ToList())
            if (Config.Game(id) != null) await SyncGameAsync(id, ct);
    }

    public static int PendingCount() =>
        Config.Current.Games.Sum(g => SlotService.Load(g.Id).Slots.Count(s => s.CloudFileId == null));
}



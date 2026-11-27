using System.Diagnostics;
using System.Windows;
using Gamyncs.Core;
using Gamyncs.Services;

namespace Gamyncs.Ui;

/// <summary>Right-click actions shared by the save windows.</summary>
public static class SlotActions
{
    public static string Describe(SaveSlot s) =>
        $"{(string.IsNullOrEmpty(s.Label) ? (s.Kind == SlotKind.Auto ? "Autosave" : "Manual save") : s.Label)} · {s.DeviceName} · {Fmt.Date(s.CreatedUtc)} · {Fmt.Size(s.SizeBytes)}";

    /// <summary>When all 7 manual slots are used, asks which one to replace. Returns false if cancelled.</summary>
    public static bool PickManualToReplace(Window? owner, GameEntry game, out string? replaceId)
    {
        replaceId = null;
        var manuals = SlotService.Manuals(SlotService.Load(game.Id));
        if (manuals.Count < SlotService.MaxManual) return true;
        var idx = XpDialog.Choose(owner, "Manual saves are full",
            $"All {SlotService.MaxManual} manual save slots are in use. Pick one to replace:",
            manuals.Select(Describe).ToList(), "Replace");
        if (idx < 0) return false;
        replaceId = manuals[idx].Id;
        return true;
    }

    public static async Task<bool> MoveToManualAsync(Window? owner, GameEntry game, SaveSlot slot)
    {
        if (!PickManualToReplace(owner, game, out var replaceId)) return false;
        try
        {
            await Sync.EnsureLocalAsync(game.Id, slot);
            SlotService.CopyToManual(game.Id, slot, replaceId);
            BackgroundSync(game.Id);
            return true;
        }
        catch (Exception ex)
        {
            XpDialog.Error(owner, "Move to manual save", ex.Message);
            return false;
        }
    }

    public static bool Rename(Window? owner, GameEntry game, SaveSlot slot)
    {
        var name = XpDialog.Input(owner, "Rename save", "Name for this save:", slot.Label);
        if (name == null) return false;
        SlotService.Rename(game.Id, slot.Id, name);
        BackgroundSync(game.Id);
        return true;
    }

    public static bool Delete(Window? owner, GameEntry game, SaveSlot slot)
    {
        var what = slot.Kind == SlotKind.Auto ? "autosave" : "manual save";
        if (!XpDialog.Confirm(owner, "Delete save",
                $"Delete this {what}?\n\n{Describe(slot)}\n\nIt will be removed from this PC and from Google Drive. Your current game files are not touched.",
                "Delete", "Cancel"))
            return false;
        SlotService.Delete(game.Id, slot.Id);
        BackgroundSync(game.Id);
        return true;
    }

    public static void OpenSaveFolder(Window? owner, GameEntry game)
    {
        if (Directory.Exists(game.SaveDir))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{game.SaveDir}\"") { UseShellExecute = true });
        else
            XpDialog.Info(owner, game.Name, "The save folder doesn't exist on this PC yet:\n" + game.SaveDir);
    }

    /// <summary>Loads a slot into the game's save folder (outside of a launch).</summary>
    public static async Task<bool> LoadAsync(Window? owner, GameEntry game, SaveSlot slot)
    {
        if (!XpDialog.Confirm(owner, "Load save",
                $"Replace the current save files of {game.Name} with this save?\n\n{Describe(slot)}\n\n" +
                "Your current files are kept as a safety copy first.", "Load", "Cancel"))
            return false;
        var progress = new XpProgress(game.Name, "Loading save…");
        progress.Show();
        try
        {
            var current = SaveArchiver.HashFolder(game.SaveDir);
            var m = SlotService.Load(game.Id);
            if (current != "" && m.Slots.All(s => s.Hash != current))
                await Task.Run(() => SlotService.Capture(game, SlotKind.Auto, "Kept before loading"));
            await Sync.EnsureLocalAsync(game.Id, slot);
            await Task.Run(() => SlotService.Restore(game, slot));
            BackgroundSync(game.Id);
            progress.Done();
            return true;
        }
        catch (Exception ex)
        {
            progress.Done();
            XpDialog.Error(owner, "Load save", "Could not load the save: " + ex.Message + "\n\nYour current save was not changed.");
            return false;
        }
    }

    /// <summary>
    /// Stores changed save folders as autosaves (see SlotService.CaptureIfChanged). Hashing runs in the
    /// background; settings are written on the caller's thread. Returns the games that got a new autosave.
    /// </summary>
    public static async Task<List<GameEntry>> CaptureChangedAsync(IEnumerable<GameEntry> games)
    {
        var cfg = Config.Current;
        var saved = new List<GameEntry>();
        foreach (var g in games.ToList())
        {
            cfg.LastSyncedHash.TryGetValue(g.Id, out var baseHash);
            try
            {
                var (hash, slot) = await Task.Run(() => SlotService.CaptureIfChanged(g, baseHash));
                if (hash != "" && hash != baseHash) cfg.LastSyncedHash[g.Id] = hash;
                if (slot != null) saved.Add(g);
            }
            catch (Exception ex) { Log.Write($"[{g.Name}] save on sync failed: {ex.Message}"); }
        }
        Config.Save();
        return saved;
    }

    public static void BackgroundSync(string gameId)
    {
        if (!Sync.Enabled) return;
        _ = Task.Run(async () =>
        {
            try { await Sync.SyncGameAsync(gameId); }
            catch (Exception ex) { Log.Write("Background sync: " + ex.Message); }
        });
    }
}

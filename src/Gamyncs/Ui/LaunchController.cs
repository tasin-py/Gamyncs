using System.Windows;
using Gamyncs.Core;
using Gamyncs.Services;

namespace Gamyncs.Ui;

/// <summary>A row in the save picker: either the current files on this PC or a stored autosave.</summary>
public sealed class PickRow
{
    public SaveSlot? Slot { get; init; }          // null = current files on this PC
    public string Source { get; init; } = "";      // "This PC (current files)" / "Autosave"
    public string Device { get; init; } = "";
    public DateTime WhenUtc { get; init; }
    public long Size { get; init; }
    public string Label { get; init; } = "";
    public bool IsLatest { get; set; }
    public bool InCloud { get; init; }

    public string DateText => Fmt.Date(WhenUtc);
    public string SizeText => Fmt.Size(Size);
    public string Title => string.IsNullOrEmpty(Label) ? Source : $"{Source} · \"{Label}\"";
    public string CloudText => Slot == null ? "On this PC" : InCloud ? "In cloud" : "Waiting to upload";
}

public sealed class LaunchPlan
{
    public required GameEntry Game { get; init; }
    public required List<PickRow> Rows { get; init; }
    public PickRow? Default { get; init; }
    public bool Conflict { get; init; }
    public bool Offline { get; init; }
    public string LocalHash { get; init; } = "";
}

/// <summary>Sync → pick save → play → upload. Used by shortcuts (--launch) and the Play button.</summary>
public static class LaunchController
{
    private static bool _running;

    public static async Task RunAsync(string gameId, Window? owner)
    {
        if (_running) return;
        _running = true;
        try { await RunCoreAsync(gameId, owner); }
        finally { _running = false; }
    }

    /// <summary>
    /// Asks where a game is installed on this PC (games synced from another PC start without a location).
    /// Returns true once the game has a working exe here.
    /// </summary>
    public static bool AskLocation(GameEntry game, Window? owner)
    {
        if (!XpDialog.Confirm(owner, game.Name,
                $"Where is {game.Name} installed on this PC?\n\nChoose its .exe once and Gamyncs will remember it.",
                "Choose .exe…", "Cancel"))
            return false;
        var w = new GameEditWindow(game);
        if (owner != null && owner.IsVisible) w.Owner = owner;
        if (w.ShowDialog() == true && game.IsLocated) return true;
        Config.Reload();
        return false;
    }

    private static async Task RunCoreAsync(string gameId, Window? owner)
    {
        var game = Config.Game(gameId);
        if (game == null)
        {
            XpDialog.Error(owner, "Gamyncs", "This game is no longer in Gamyncs. The shortcut may be old.");
            return;
        }
        if (!game.IsLocated && !AskLocation(game, owner)) return;
        game = Config.Game(gameId)!;
        if (!game.HasSaveDir)
        {
            XpDialog.Show(owner, game.Name, "The save folder for this game is not set. Open Gamyncs and set it in the game's settings first.", XpIcon.Warning);
            return;
        }
        if (GameProcess.IsRunning(game))
        {
            XpDialog.Info(owner, game.Name, $"{game.Name} is already running.");
            return;
        }

        // 1. Check the cloud
        var progress = new XpProgress(game.Name, "Checking your saves…");
        if (owner != null && owner.IsVisible) { progress.Owner = owner; progress.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        progress.Show();

        LaunchPlan plan;
        try { plan = await BuildPlanAsync(game); }
        finally { progress.Done(); }

        // 2. Someone else playing?
        var m = SlotService.Load(game.Id);
        if (m.Lock != null && m.Lock.DeviceId != Config.Current.DeviceId && m.Lock.SinceUtc > DateTime.UtcNow.AddHours(-12))
        {
            var go = XpDialog.Show(owner, game.Name,
                $"{game.Name} looks like it's being played on \"{m.Lock.DeviceName}\" (since {Fmt.Date(m.Lock.SinceUtc)}).\n\n" +
                "If you play here too, one of the two progress files will end up as an older autosave.",
                XpIcon.Warning, "Play anyway", "Cancel");
            if (go != 0) return;
        }

        // 3. Pick a save
        PickRow? choice = plan.Default;
        bool showPicker = plan.Rows.Count > 1 && (game.AskBeforeLaunch || plan.Conflict);
        if (showPicker)
        {
            var picker = new SavePickerWindow(plan);
            if (owner != null && owner.IsVisible) { picker.Owner = owner; picker.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            if (picker.ShowDialog() != true) return;
            choice = picker.Chosen;
            game = Config.Game(gameId)!; // "don't ask again" may have changed it
        }

        // 4. Put the chosen save in place
        if (!await ApplyChoiceAsync(game, plan, choice, owner)) return;

        // 5. Play
        if (Sync.Enabled) { try { await Sync.SetLockAsync(game.Id, true); } catch (Exception ex) { Log.Write("Lock: " + ex.Message); } }
        System.Diagnostics.Process proc;
        try { proc = GameProcess.Start(game); }
        catch (Exception ex)
        {
            XpDialog.Error(owner, game.Name, "Could not start the game: " + ex.Message);
            if (Sync.Enabled) { try { await Sync.SetLockAsync(game.Id, false); } catch { } }
            return;
        }

        game.LastPlayedUtc = DateTime.UtcNow;
        Config.Save();
        if (owner != null) owner.WindowState = WindowState.Minimized;
        Native.TrimMemory(); // stay tiny while you play
        Log.Write($"[{game.Name}] started");
        var played = System.Diagnostics.Stopwatch.StartNew();
        await GameProcess.WaitForGameToCloseAsync(game, proc);
        Log.Write($"[{game.Name}] closed after {(int)played.Elapsed.TotalMinutes} min {played.Elapsed.Seconds} s");

        // 6. Save + upload
        await AfterPlayAsync(game, owner);
        if (owner != null) { owner.WindowState = WindowState.Normal; owner.Activate(); }
    }

    public static async Task<LaunchPlan> BuildPlanAsync(GameEntry game)
    {
        bool offline = false;
        GameManifest m;
        try { m = await Sync.SyncGameAsync(game.Id); }
        catch (Exception ex)
        {
            Log.Write($"[{game.Name}] sync before launch failed: {ex.Message}");
            offline = true;
            m = SlotService.Load(game.Id);
        }

        var cfg = Config.Current;
        var localHash = await Task.Run(() => SaveArchiver.HashFolder(game.SaveDir));
        cfg.LastSyncedHash.TryGetValue(game.Id, out var baseHash);
        var autos = SlotService.Autos(m);
        var latest = autos.FirstOrDefault();

        var rows = new List<PickRow>();
        // The picker lists autosaves; show the current files as their own row unless one of them matches.
        bool localIsStored = localHash != "" && autos.Any(s => s.Hash == localHash);
        PickRow? localRow = null;
        if (localHash != "" && !localIsStored)
        {
            var (size, _) = SaveArchiver.Measure(game.SaveDir);
            localRow = new PickRow
            {
                Source = "This PC (current files)", Device = cfg.DeviceName, Size = size,
                WhenUtc = LatestWrite(game.SaveDir),
            };
            rows.Add(localRow);
        }
        foreach (var s in autos)
            rows.Add(new PickRow
            {
                Slot = s, Source = "Autosave", Device = s.DeviceName, WhenUtc = s.CreatedUtc, Size = s.SizeBytes,
                Label = s.Label, InCloud = s.CloudFileId != null,
            });

        rows = rows.OrderByDescending(r => r.WhenUtc).ToList();
        if (rows.Count > 0) rows[0].IsLatest = true;

        // Decide what changed since the last sync (by content, not file dates).
        bool localChanged = localRow != null && (string.IsNullOrEmpty(baseHash) || localHash != baseHash);
        bool cloudChanged = latest != null && latest.Hash != localHash && latest.Hash != baseHash;
        bool conflict = localChanged && cloudChanged && !string.IsNullOrEmpty(baseHash);

        // Always preselect the newest save; on a conflict the countdown is off so the user confirms.
        PickRow? def = rows.FirstOrDefault();

        return new LaunchPlan { Game = game, Rows = rows, Default = def, Conflict = conflict, Offline = offline, LocalHash = localHash };
    }

    private static DateTime LatestWrite(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.UtcNow).Max();
        }
        catch { return DateTime.UtcNow; }
    }

    /// <summary>Makes the live save folder match the choice. Unsaved local progress is kept as an autosave first.</summary>
    public static async Task<bool> ApplyChoiceAsync(GameEntry game, LaunchPlan plan, PickRow? choice, Window? owner)
    {
        if (choice?.Slot == null) return true; // play with the current files
        var slot = choice.Slot;
        if (slot.Hash == plan.LocalHash) return true; // already in place

        var progress = new XpProgress(game.Name, "Loading the save you picked…");
        progress.Show();
        try
        {
            // Keep local progress that isn't stored anywhere yet.
            if (plan.Rows.Any(r => r.Slot == null))
            {
                var kept = await Task.Run(() => SlotService.Capture(game, SlotKind.Auto, "Kept before loading"));
                Log.Write($"[{game.Name}] kept local progress as autosave {kept.Id}");
            }
            await Sync.EnsureLocalAsync(game.Id, slot);
            await Task.Run(() => SlotService.Restore(game, slot));
            if (Sync.Enabled) _ = Task.Run(() => Sync.SyncGameAsync(game.Id)).ContinueWith(t => { if (t.Exception != null) Log.Write("Sync: " + t.Exception.GetBaseException().Message); });
            return true;
        }
        catch (Exception ex)
        {
            progress.Done();
            Log.Write($"[{game.Name}] load failed: {ex}");
            var r = XpDialog.Show(owner, game.Name, "Could not load that save: " + ex.Message + "\n\nYour current save was not changed.",
                XpIcon.Error, "Play with current save", "Cancel");
            return r == 0;
        }
        finally { progress.Done(); }
    }

    private static async Task AfterPlayAsync(GameEntry game, Window? owner)
    {
        var progress = new XpProgress(game.Name, "Saving your progress…");
        progress.Show();
        try
        {
            var hash = await Task.Run(() => SaveArchiver.HashFolder(game.SaveDir));
            Config.Current.LastSyncedHash.TryGetValue(game.Id, out var baseHash);
            var m = SlotService.Load(game.Id);
            bool alreadyStored = m.Slots.Any(s => s.Kind == SlotKind.Auto && s.Hash == hash);
            if (hash != "" && hash != baseHash && !alreadyStored)
            {
                await Task.Run(() => SlotService.Capture(game, SlotKind.Auto));
            }
            if (hash != "")
            {
                Config.Current.LastSyncedHash[game.Id] = hash;
                Config.Save();
            }

            if (Sync.Enabled)
            {
                progress.Message = "Syncing…";
                try
                {
                    await Sync.SyncGameAsync(game.Id);
                    await Sync.SetLockAsync(game.Id, false);
                }
                catch (Exception ex)
                {
                    Log.Write($"[{game.Name}] upload after play failed: {ex.Message}");
                    progress.Done();
                    XpDialog.Show(owner, game.Name,
                        "Your progress is saved on this PC, but it could not be uploaded right now (" + ex.Message + ").\n\n" +
                        "Gamyncs will upload it next time you open a game, or automatically if \"Start with Windows\" is on.",
                        XpIcon.Warning);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"[{game.Name}] after-play failed: {ex}");
            progress.Done();
            XpDialog.Error(owner, game.Name, "Could not save your progress as an autosave: " + ex.Message);
        }
        finally { progress.Done(); }
    }
}

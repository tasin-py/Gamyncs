// Smoke tests for Gamyncs' save logic. Runs against a throw-away data folder; never touches real saves.
using Gamyncs.Core;
using Gamyncs.Services;
using Gamyncs.Ui;

if (args.Length == 2 && args[0] == "seed")
{
    // Demo data for looking at the windows: GAMYNCS_DATA_DIR must already point at a scratch folder.
    var root = args[1];
    var gameDir = Path.Combine(root, "DemoGame");
    Directory.CreateDirectory(gameDir);
    var exe = Path.Combine(gameDir, "gta-vc.exe");
    // harmless stand-in exe that exits at once; the icon comes from explorer.exe
    File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "whoami.exe"), exe, true);
    var iconSource = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    var saves = Path.Combine(root, "DemoSaves");
    Directory.CreateDirectory(saves);
    var g = new GameEntry { Id = "demo", Name = "GTA Vice City", ExePath = exe, ExeFileName = "gta-vc.exe", SaveDir = saves };
    Config.Current.Games.Clear();
    Config.Current.Games.Add(g);
    Config.Current.DeviceName = "Gaming PC";
    var t2 = new Thread(() => IconService.ExtractToPng(iconSource, AppPaths.IconFile(g.Id)));
    t2.SetApartmentState(ApartmentState.STA); t2.Start(); t2.Join();
    string[] devices = { "Laptop", "Gaming PC", "Laptop", "Gaming PC", "Gaming PC" };
    for (int i = 0; i < 5; i++)
    {
        File.WriteAllText(Path.Combine(saves, "GTAVCsf1.b"), "slot " + i + new string('x', 2000 * (i + 1)));
        var s = SlotService.Capture(g, SlotKind.Auto, i == 1 ? "Before Phnom Penh '86" : "");
        var mm = SlotService.Load(g.Id);
        var ss = mm.Slots.First(x => x.Id == s.Id);
        ss.DeviceName = devices[i];
        ss.CreatedUtc = DateTime.UtcNow.AddHours(-(5 - i) * 7);
        if (i < 4) ss.CloudFileId = "x";
        SlotService.Save(mm);
    }
    Config.Current.LastSyncedHash[g.Id] = SlotService.Autos(SlotService.Load(g.Id))[1].Hash;
    File.WriteAllText(Path.Combine(saves, "GTAVCsf1.b"), "local unsaved progress");
    SlotService.Capture(g, SlotKind.Manual, "100% completion");
    Config.Save();
    Console.WriteLine("seeded");
    return 0;
}

var work = Path.Combine(Path.GetTempPath(), "gamyncs-smoke-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(work);
Environment.SetEnvironmentVariable("GAMYNCS_DATA_DIR", Path.Combine(work, "data"));

int passed = 0, failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { passed++; Console.WriteLine($"  PASS  {name}"); }
    else { failed++; Console.WriteLine($"  FAIL  {name} {detail}"); }
}
void Write(string dir, string file, string text)
{
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, file), text);
}

try
{
    Check("data folder is isolated", AppPaths.Root.StartsWith(work));

    // ---- path templates ----
    var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    var sample = Path.Combine(docs, "GTA Vice City User Files");
    var tpl = PathTemplates.ToTemplate(sample);
    Check("template uses %DOCUMENTS%", tpl == @"%DOCUMENTS%\GTA Vice City User Files", tpl);
    Check("template round-trips", PathTemplates.FromTemplate(tpl).Equals(sample, StringComparison.OrdinalIgnoreCase));

    // ---- fake game ----
    var saveDir = Path.Combine(work, "SaveFolder");
    Write(saveDir, "GTAVCsf1.b", "progress-1");
    Write(Path.Combine(saveDir, "sub"), "settings.ini", "a=1");
    var game = new GameEntry { Name = "Test Game", ExePath = Path.Combine(work, "game", "game.exe"), SaveDir = saveDir };
    Config.Current.Games.Add(game);
    Config.Save();

    // ---- hashing ----
    var h1 = SaveArchiver.HashFolder(saveDir);
    Check("hash is stable", h1 == SaveArchiver.HashFolder(saveDir));
    File.SetLastWriteTimeUtc(Path.Combine(saveDir, "GTAVCsf1.b"), DateTime.UtcNow.AddDays(-3));
    Check("hash ignores file dates", h1 == SaveArchiver.HashFolder(saveDir));
    Write(saveDir, "GTAVCsf1.b", "progress-2");
    var h2 = SaveArchiver.HashFolder(saveDir);
    Check("hash changes with content", h1 != h2);
    Check("empty folder hash is empty", SaveArchiver.HashFolder(Path.Combine(work, "nope")) == "");

    // ---- 7 rolling autosaves ----
    var firstIds = new List<string>();
    for (int i = 1; i <= 9; i++)
    {
        Write(saveDir, "GTAVCsf1.b", "progress-auto-" + i);
        var s = SlotService.Capture(game, SlotKind.Auto);
        if (i <= 2) firstIds.Add(s.Id);
        Thread.Sleep(15);
    }
    var m = SlotService.Load(game.Id);
    Check("only 7 autosaves kept", SlotService.Autos(m).Count == 7, $"got {SlotService.Autos(m).Count}");
    Check("oldest 2 removed", firstIds.All(id => m.Slots.All(s => s.Id != id)) && firstIds.All(m.DeletedIds.Contains));
    Check("oldest zips deleted", firstIds.All(id => !File.Exists(AppPaths.SlotZip(game.Id, id))));
    Check("newest autosave first", SlotService.Autos(m)[0].Hash == SaveArchiver.HashFolder(saveDir));
    Check("manifest marked for upload", m.Dirty);

    // ---- restore with safety copy ----
    var target = SlotService.Autos(m)[3];
    Write(saveDir, "GTAVCsf1.b", "unsaved-local-progress");
    SlotService.Restore(game, target);
    Check("restore puts the slot's files back", SaveArchiver.HashFolder(saveDir) == target.Hash);
    Check("safety copy taken before restore", Directory.GetFiles(AppPaths.SafetyDir(game.Id), "*.zip").Length == 1);
    Check("no leftover temp folders", Directory.GetDirectories(work).All(d => !d.Contains(".gamyncs-")));
    Check("base hash updated", Config.Current.LastSyncedHash[game.Id] == target.Hash);

    // damaged download must not touch the live folder
    var before = SaveArchiver.HashFolder(saveDir);
    var bad = new SaveSlot { Id = "bad", Hash = "0000", Kind = SlotKind.Auto };
    File.Copy(AppPaths.SlotZip(game.Id, target.Id), AppPaths.SlotZip(game.Id, "bad"));
    bool threw = false;
    try { SlotService.Restore(game, bad); } catch (InvalidDataException) { threw = true; }
    Check("damaged save is rejected", threw);
    Check("live folder untouched after rejected restore", SaveArchiver.HashFolder(saveDir) == before);

    // ---- manual slots ----
    for (int i = 1; i <= 7; i++)
    {
        Write(saveDir, "GTAVCsf1.b", "manual-" + i);
        SlotService.Capture(game, SlotKind.Manual, "Manual " + i);
    }
    bool full = false;
    try { SlotService.Capture(game, SlotKind.Manual); } catch (ManualSlotsFullException) { full = true; }
    Check("8th manual save is refused", full);
    m = SlotService.Load(game.Id);
    var replace = SlotService.Manuals(m).Last();
    SlotService.Capture(game, SlotKind.Manual, "Replaced", replace.Id);
    m = SlotService.Load(game.Id);
    Check("replace keeps 7 manual saves", SlotService.Manuals(m).Count == 7);
    Check("replaced slot is gone", m.Slots.All(s => s.Id != replace.Id));
    Check("manual saves don't push out autosaves", SlotService.Autos(m).Count == 7);

    var manualToDelete = SlotService.Manuals(m)[0];
    SlotService.Delete(game.Id, manualToDelete.Id);
    m = SlotService.Load(game.Id);
    var auto = SlotService.Autos(m)[0];
    var copy = SlotService.CopyToManual(game.Id, auto);
    m = SlotService.Load(game.Id);
    Check("move to manual keeps the autosave", m.Slots.Any(s => s.Id == auto.Id));
    Check("move to manual adds a manual copy", m.Slots.Any(s => s.Id == copy.Id && s.Kind == SlotKind.Manual && s.Hash == auto.Hash));

    SlotService.Rename(game.Id, copy.Id, "Before final mission");
    Check("rename sticks", SlotService.Load(game.Id).Slots.First(s => s.Id == copy.Id).Label == "Before final mission");

    // ---- cloud merge ----
    var local = new GameManifest { GameId = "g", UpdatedUtc = DateTime.UtcNow };
    var cloud = new GameManifest { GameId = "g", UpdatedUtc = DateTime.UtcNow.AddMinutes(-5) };
    SaveSlot S(string id, SlotKind k, int minutesAgo, string label = "") =>
        new() { Id = id, Kind = k, CreatedUtc = DateTime.UtcNow.AddMinutes(-minutesAgo), Label = label };
    local.Slots.AddRange(new[] { S("A", SlotKind.Auto, 30), S("B", SlotKind.Auto, 20, "new name") });
    local.DeletedIds.Add("X");
    cloud.Slots.AddRange(new[] { S("B", SlotKind.Auto, 20, "old name"), S("C", SlotKind.Auto, 10), S("X", SlotKind.Auto, 40) });
    cloud.Slots[0].CloudFileId = "drive-b";
    var merged = Sync.Merge(local, cloud);
    var ids = merged.Slots.Select(s => s.Id).OrderBy(x => x).ToList();
    Check("merge unions both sides", ids.SequenceEqual(new[] { "A", "B", "C" }), string.Join(",", ids));
    Check("merge applies deletes from either side", merged.Slots.All(s => s.Id != "X"));
    Check("merge keeps newer label", merged.Slots.First(s => s.Id == "B").Label == "new name");
    Check("merge keeps cloud file id", merged.Slots.First(s => s.Id == "B").CloudFileId == "drive-b");

    var many = new GameManifest { GameId = "g" };
    for (int i = 0; i < 10; i++) many.Slots.Add(S("auto" + i, SlotKind.Auto, i * 10));
    var trimmed = Sync.Merge(many, new GameManifest { GameId = "g" });
    Check("merge trims to 7 newest autosaves", SlotService.Autos(trimmed).Count == 7 && trimmed.Slots.All(s => s.Id != "auto9"));

    // ---- launch decisions (no cloud: Sync disabled in tests) ----
    var game2 = new GameEntry { Name = "Decide", ExePath = game.ExePath, SaveDir = Path.Combine(work, "Save2") };
    Config.Current.Games.Add(game2);
    Write(game2.SaveDir, "s.sav", "v1");
    var v1 = SlotService.Capture(game2, SlotKind.Auto);
    Config.Current.LastSyncedHash[game2.Id] = v1.Hash;

    // a) another PC made v2 (newer), this PC still on v1  -> pick the autosave
    Write(game2.SaveDir, "s.sav", "v2");
    var v2 = SlotService.Capture(game2, SlotKind.Auto);
    var v2m = SlotService.Load(game2.Id); v2m.Slots.First(s => s.Id == v2.Id).DeviceName = "Laptop"; v2m.Slots.First(s => s.Id == v2.Id).DeviceId = "laptop-id"; SlotService.Save(v2m);
    Write(game2.SaveDir, "s.sav", "v1"); // this PC's files are still v1
    var plan = await LaunchController.BuildPlanAsync(game2);
    Check("cloud newer -> picks latest autosave", plan.Default?.Slot?.Id == v2.Id && !plan.Conflict,
        $"default={plan.Default?.Source}/{plan.Default?.Slot?.Id} conflict={plan.Conflict}");

    // b) this PC played offline (local v3), cloud still at base -> keep local
    Config.Current.LastSyncedHash[game2.Id] = v2.Hash;
    Write(game2.SaveDir, "s.sav", "v3-local");
    plan = await LaunchController.BuildPlanAsync(game2);
    Check("local newer -> keeps current files", plan.Default != null && plan.Default.Slot == null && !plan.Conflict,
        $"default={plan.Default?.Source} conflict={plan.Conflict}");
    Check("current files are listed", plan.Rows.Any(r => r.Slot == null));
    Check("exactly one Latest", plan.Rows.Count(r => r.IsLatest) == 1);

    // c) both changed -> conflict
    Write(game2.SaveDir, "s.sav", "v4-other");
    var v4 = SlotService.Capture(game2, SlotKind.Auto);
    Write(game2.SaveDir, "s.sav", "v3-local");
    plan = await LaunchController.BuildPlanAsync(game2);
    Check("both changed -> conflict", plan.Conflict, $"default={plan.Default?.Source}");

    // d) in sync -> nothing to choose
    Config.Current.LastSyncedHash[game2.Id] = v4.Hash;
    Write(game2.SaveDir, "s.sav", "v4-other");
    plan = await LaunchController.BuildPlanAsync(game2);
    Check("in sync -> current files not listed twice", plan.Rows.All(r => r.Slot != null) && !plan.Conflict);
    Check("in sync -> default is the matching autosave", plan.Default?.Slot?.Hash == v4.Hash);

    // ---- Sync now / Refresh: progress from playing outside Gamyncs ----
    Directory.CreateDirectory(Path.GetDirectoryName(game2.ExePath)!);
    if (!File.Exists(game2.ExePath)) File.WriteAllText(game2.ExePath, ""); // "installed" on this PC
    var (hSame, none) = SlotService.CaptureIfChanged(game2, Config.Current.LastSyncedHash[game2.Id]);
    Check("sync: unchanged folder is not saved again", none == null && hSame == v4.Hash);
    Write(game2.SaveDir, "s.sav", "v5-played-outside");
    var played = DateTime.UtcNow.AddHours(-3);
    File.SetLastWriteTimeUtc(Path.Combine(game2.SaveDir, "s.sav"), played);
    var (h5, s5) = SlotService.CaptureIfChanged(game2, Config.Current.LastSyncedHash[game2.Id]);
    Check("sync: changed folder becomes an autosave", s5 != null && s5.Hash == h5 && s5.Kind == SlotKind.Auto);
    Check("sync: autosave dated when the game wrote it", s5 != null && Math.Abs((s5.CreatedUtc - played).TotalSeconds) < 2,
        $"{s5?.CreatedUtc:o} vs {played:o}");
    var (_, again) = SlotService.CaptureIfChanged(game2, v4.Hash);
    Check("sync: already stored folder is not duplicated", again == null);

    // ---- renaming this PC ----
    SlotService.RenameDevice(Config.Current.DeviceId, "New PC name");
    var renamed = SlotService.Load(game2.Id);
    Check("rename PC: this PC's saves show the new name",
        renamed.Slots.Where(s => s.DeviceId == Config.Current.DeviceId).All(s => s.DeviceName == "New PC name"));
    Check("rename PC: other PCs' saves keep their name", renamed.Slots.Any(s => s.DeviceName == "Laptop"));
    Check("rename PC: marked for upload", renamed.Dirty);

    // ---- name guessing ----
    var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
    if (File.Exists(notepad)) Check("guess name from exe", SaveLocator.GuessName(notepad).Contains("Notepad", StringComparison.OrdinalIgnoreCase), SaveLocator.GuessName(notepad));

    // ---- icon extraction ----
    var png = Path.Combine(work, "icon.png");
    var exeForIcon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    var gotIcon = false;
    var t = new Thread(() => gotIcon = IconService.ExtractToPng(exeForIcon, png));
    t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
    Check("icon extracted from exe", gotIcon && new FileInfo(png).Length > 500);
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine("  CRASH " + ex);
}
finally
{
    try { Directory.Delete(work, true); } catch { }
}

Console.WriteLine($"\n{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;


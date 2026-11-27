using System.Windows;
using System.Windows.Threading;
using Gamyncs.Core;
using Gamyncs.Services;
using Gamyncs.Ui;

namespace Gamyncs;

/// <summary>
/// Start modes:
///   Gamyncs.exe                 main window
///   Gamyncs.exe --launch {id}   sync, pick save, play, upload (used by shortcuts; no main window)
///   Gamyncs.exe --tray          start hidden in the tray (Start with Windows)
///   Gamyncs.exe --add-desktop-shortcut   create Gamyncs' desktop shortcut and exit (installer)
///   Gamyncs.exe --uninstall-cleanup      remove game shortcuts + autostart and exit (uninstaller)
/// </summary>
public partial class App : Application
{
    // A separate data folder (GAMYNCS_DATA_DIR, used for testing) is a separate instance.
    private static readonly string InstanceTag = Environment.GetEnvironmentVariable("GAMYNCS_DATA_DIR") is { Length: > 0 } dir
        ? "." + dir.ToUpperInvariant().Aggregate(2166136261u, (h, c) => (h ^ c) * 16777619u) : ""; // stable FNV-1a
    private static readonly string UiMutexName = "Gamyncs.UI.SingleInstance" + InstanceTag;
    private static readonly string ShowEventName = "Gamyncs.UI.Show" + InstanceTag;

    private Mutex? _uiMutex;
    private EventWaitHandle? _showEvent;
    private TrayHost? _tray;
    public static bool StartedInTray { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        var args = e.Args;

        try
        {
            ThemeService.Apply(Config.Current.Theme); // before any window, so the --launch picker is themed too

            if (args.Length >= 2 && args[0].Equals("--launch", StringComparison.OrdinalIgnoreCase))
            {
                await LaunchController.RunAsync(args[1], owner: null);
                Shutdown();
                return;
            }

            if (args.Length >= 1 && args[0].Equals("--add-desktop-shortcut", StringComparison.OrdinalIgnoreCase))
            {
                // Called by the installer's finish page; no window.
                try { ShortcutService.CreateAppDesktop(); } catch (Exception ex) { Log.Write("Desktop shortcut: " + ex.Message); }
                Shutdown();
                return;
            }

            if (args.Length >= 1 && args[0].Equals("--uninstall-cleanup", StringComparison.OrdinalIgnoreCase))
            {
                // Called by the uninstaller: remove everything Gamyncs put outside its folder (not your saves).
                try
                {
                    foreach (var g in Config.Current.Games) ShortcutService.RemoveAll(g);
                    var games = Path.GetDirectoryName(ShortcutService.StartMenuPath(new GameEntry { Name = "x" }))!;
                    if (Directory.Exists(games) && !Directory.EnumerateFileSystemEntries(games).Any()) Directory.Delete(games);
                    if (File.Exists(ShortcutService.AppDesktopPath)) File.Delete(ShortcutService.AppDesktopPath);
                    AutostartService.Set(false);
                }
                catch (Exception ex) { Log.Write("Uninstall cleanup: " + ex.Message); }
                Shutdown();
                return;
            }

            // Only one main window/tray instance; a second start just brings the first one forward.
            _uiMutex = new Mutex(true, UiMutexName, out bool first);
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            if (!first)
            {
                _showEvent.Set();
                Shutdown();
                return;
            }
            ListenForShowRequests();

            ApplyDefaultAutostart();
            if (Config.Current.ShortcutIconsVersion < 1)
            {
                // Shortcuts made before 1.1.3 used the exe's icon; give them the game's icon (custom or not).
                foreach (var g in Config.Current.Games) ShortcutService.Refresh(g);
                Config.Current.ShortcutIconsVersion = 1;
                Config.Save();
            }
            StartedInTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
            _tray = new TrayHost(ShowMain, ExitApp);
            if (StartedInTray)
            {
                Native.TrimMemory();
            }
            else
            {
                ShowMain();
            }
        }
        catch (Exception ex)
        {
            Log.Write("Startup failed: " + ex);
            XpDialog.Error(null, "Gamyncs", "Gamyncs could not start: " + ex.Message);
            Shutdown();
        }
    }

    private void ListenForShowRequests()
    {
        var handle = _showEvent!;
        var t = new Thread(() =>
        {
            while (true)
            {
                try { handle.WaitOne(); } catch { return; }
                Dispatcher.BeginInvoke(ShowMain);
            }
        }) { IsBackground = true, Name = "Gamyncs show listener" };
        t.Start();
    }

    public void ShowMain()
    {
        var main = Windows.OfType<MainWindow>().FirstOrDefault();
        if (main == null)
        {
            main = new MainWindow();
            main.Closed += (_, _) =>
            {
                // "Close to tray" (on by default) keeps Gamyncs in the tray; the tray menu has Exit.
                if (Config.Current.CloseToTray) Native.TrimMemory();
                else ExitApp();
            };
            main.Show();
        }
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
    }

    /// <summary>
    /// New installs and upgraded configs start with Windows by default; write that to the registry once.
    /// Skipped for test/demo data folders so they never register a temporary copy.
    /// </summary>
    private static void ApplyDefaultAutostart()
    {
        var cfg = Config.Current;
        if (!cfg.ApplyAutostart) return;
        if (Environment.GetEnvironmentVariable("GAMYNCS_DATA_DIR") is { Length: > 0 }) return;
        try { AutostartService.Set(cfg.StartWithWindows); }
        catch (Exception ex) { Log.Write("Autostart: " + ex.Message); }
        cfg.ApplyAutostart = false;
        Config.Save();
    }

    public void ExitApp()
    {
        _tray?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _uiMutex?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Unhandled: " + e.Exception);
        XpDialog.Error(null, "Gamyncs", "Something went wrong: " + e.Exception.Message);
        e.Handled = true;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gamyncs.Core;
using Gamyncs.Services;
using Microsoft.Win32;

namespace Gamyncs.Ui;

public sealed class GameTile
{
    public required GameEntry Game { get; init; }
    public ImageSource? Icon { get; init; }
    public string Name => Game.Name;
    public string Status { get; init; } = "";
    public string Status2 { get; init; } = "";
    public double IconOpacity => Game.IsLocated ? 1 : 0.45;
}

public partial class MainWindow : XpWindow
{
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Gamyncs {AppInfo.VersionText}";
        Loaded += async (_, _) =>
        {
            Refresh();
            await SyncLibraryAsync(quiet: true);
        };
    }

    private GameEntry? Selected => (GamesList.SelectedItem as GameTile)?.Game;

    public void Refresh()
    {
        var selId = Selected?.Id;
        var tiles = Config.Current.Games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Select(g =>
        {
            var m = SlotService.Load(g.Id);
            var latest = m.Slots.OrderByDescending(s => s.CreatedUtc).FirstOrDefault();
            int pending = m.Slots.Count(s => s.CloudFileId == null);
            string status = !g.IsLocated ? "Not set up on this PC"
                : !g.HasSaveDir ? "Save folder not set"
                : latest == null ? "No saves yet"
                : $"Last save: {Fmt.Date(latest.CreatedUtc)}";
            string status2 = !g.IsLocated ? "Double-click to locate it" : latest == null ? "" : pending > 0 && Sync.Enabled ? $"{pending} waiting to upload" : $"on {latest.DeviceName}";
            return new GameTile
            {
                Game = g,
                Icon = (ImageSource?)IconService.LoadBitmap(AppPaths.IconFile(g.Id)) ?? AppIcon,
                Status = status,
                Status2 = status2,
            };
        }).ToList();

        GamesList.ItemsSource = tiles;
        GamesList.SelectedItem = tiles.FirstOrDefault(t => t.Game.Id == selId) ?? tiles.FirstOrDefault();
        EmptyHint.Visibility = tiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateAccount();
        UpdateSelection();
    }

    private void UpdateAccount()
    {
        var cfg = Config.Current;
        if (!GoogleDrive.IsConfigured)
        {
            AccountText.Text = "Not signed in. Saves stay on this PC until you sign in.";
            SignInLink.Visibility = Visibility.Visible; // explains what's missing when clicked
            SignOutLink.Visibility = Visibility.Collapsed;
        }
        else if (Sync.Enabled)
        {
            AccountText.Text = "Connected as " + (cfg.GoogleEmail ?? "your Google account");
            SignInLink.Visibility = Visibility.Collapsed;
            SignOutLink.Visibility = Visibility.Visible;
        }
        else
        {
            AccountText.Text = "Not signed in. Saves stay on this PC until you sign in.";
            SignInLink.Visibility = Visibility.Visible;
            SignOutLink.Visibility = Visibility.Collapsed;
        }
        var pending = Sync.Enabled ? Sync.PendingCount() : 0;
        StatusLeft.Text = Sync.Enabled
            ? (pending > 0 ? $"{pending} save(s) waiting to upload" : "All saves synced")
            : "Offline mode (not signed in)";
        StatusRight.Text = "This PC: " + cfg.DeviceName;
    }

    private void UpdateSelection()
    {
        var g = Selected;
        GameTasks.IsEnabled = g != null;
        ToolPlay.IsEnabled = ToolAuto.IsEnabled = ToolManual.IsEnabled = g != null;
        if (g == null) { DetailsText.Text = "Select a game."; return; }
        TaskPlay.Visibility = g.IsLocated ? Visibility.Visible : Visibility.Collapsed;
        TaskLocate.Visibility = g.IsLocated ? Visibility.Collapsed : Visibility.Visible;
        var m = SlotService.Load(g.Id);
        DetailsText.Text =
            $"{g.Name}\n\n" +
            $"Game: {(g.IsLocated ? Path.GetFileName(g.ExePath) : "not found on this PC")}\n" +
            $"Saves: {(g.HasSaveDir ? ShortPath(g.SaveDir) : "not set")}\n\n" +
            $"Autosaves: {SlotService.Autos(m).Count} of {SlotService.MaxAuto}\n" +
            $"Manual saves: {SlotService.Manuals(m).Count} of {SlotService.MaxManual}";
    }

    private static string ShortPath(string p)
    {
        var parts = p.TrimEnd('\\').Split('\\');
        return parts.Length <= 2 ? p : "…\\" + string.Join("\\", parts[^2..]);
    }

    private int _syncs;

    private async Task SyncLibraryAsync(bool quiet)
    {
        if (!Sync.Enabled) return;
        StatusLeft.Text = "Syncing…";
        _syncs++;
        StatusBusy.Visibility = Visibility.Visible;
        try
        {
            await Sync.SyncLibraryAsync();
            await Sync.PushPendingAsync();
        }
        catch (Exception ex)
        {
            Log.Write("Library sync: " + ex.Message);
            if (!quiet) XpDialog.Error(this, "Sync", "Couldn't sync with Google Drive: " + ex.Message);
        }
        finally
        {
            // Several syncs can overlap (sign-in, Sync now, after editing a game); hide the bar after the last.
            if (--_syncs == 0) StatusBusy.Visibility = Visibility.Collapsed;
        }
        // Games added on another PC are not searched for: a guess can pick the wrong program
        // (many games ship a "Launcher.exe"). The user picks the exe the first time they play.
        Refresh();
    }

    // ---------------- events ----------------

    private void Games_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelection();

    private void Games_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(GamesList, d) is ListBoxItem)
        {
            Play_Click(sender, e);
        }
    }

    private void Games_RightDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(GamesList, d) is ListBoxItem item)
            item.IsSelected = true;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var w = new GameEditWindow(null) { Owner = this };
        if (w.ShowDialog() != true) return;
        Refresh();
        GamesList.SelectedItem = GamesList.Items.Cast<GameTile>().FirstOrDefault(t => t.Game.Id == w.Game.Id);
        _ = SyncLibraryAsync(quiet: true);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null) return;
        var w = new GameEditWindow(g) { Owner = this };
        if (w.ShowDialog() == true) { Refresh(); _ = SyncLibraryAsync(quiet: true); }
        else Config.Reload();
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null || _busy) return;
        if (!g.IsLocated)
        {
            if (!LaunchController.AskLocation(g, this)) { Refresh(); return; }
            Refresh();
        }
        _busy = true;
        try { await LaunchController.RunAsync(g.Id, this); }
        finally { _busy = false; Refresh(); }
    }

    private void Autosaves_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null) return;
        new SavesWindow(g, SlotKind.Auto) { Owner = this }.ShowDialog();
        Refresh();
    }

    private void Manual_Click(object sender, RoutedEventArgs e)
    {
        var g = Selected;
        if (g == null) return;
        new SavesWindow(g, SlotKind.Manual) { Owner = this }.ShowDialog();
        Refresh();
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is { } g) SlotActions.OpenSaveFolder(this, g);
    }

    private void Desktop_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) return;
        try { ShortcutService.CreateDesktop(g); XpDialog.Info(this, "Desktop shortcut", $"Added \"{g.Name}\" to your desktop. It opens the game through Gamyncs so your saves sync first."); }
        catch (Exception ex) { XpDialog.Error(this, "Desktop shortcut", ex.Message); }
    }

    private void StartMenu_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) return;
        try { ShortcutService.CreateStartMenu(g); XpDialog.Info(this, "Start menu", $"Added \"{g.Name}\" to the Start menu (in the \"Gamyncs Games\" folder)."); }
        catch (Exception ex) { XpDialog.Error(this, "Start menu", ex.Message); }
    }

    private void ChangeIcon_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) return;
        var dlg = new OpenFileDialog { Title = "Choose an icon (exe, ico or image)", Filter = "Icons and images|*.exe;*.ico;*.png;*.jpg;*.jpeg;*.bmp|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        if (IconService.SetCustom(dlg.FileName, AppPaths.IconFile(g.Id))) Refresh();
        else XpDialog.Error(this, "Change icon", "Couldn't read an icon from that file.");
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) return;
        var r = XpDialog.Show(this, "Remove game",
            $"Remove {g.Name} from Gamyncs?\n\nYour game and its current save files are NOT touched.",
            XpIcon.Question, "Remove from this PC", "Remove everywhere", "Cancel");
        if (r is < 0 or 2) return;
        if (r == 1 && !XpDialog.Confirm(this, "Remove everywhere",
                $"This also removes {g.Name} and all its autosaves and manual saves from your other PCs, and moves its folder in Google Drive to the Drive trash (you can restore it from there for 30 days).",
                "Delete everywhere", "Cancel"))
            return;

        ShortcutService.RemoveAll(g);
        Config.Current.Games.Remove(g);
        Config.Current.LastSyncedHash.Remove(g.Id);
        Config.Save();
        if (r == 1)
        {
            try { await Sync.RemoveGameAsync(g.Id); }
            catch (Exception ex) { XpDialog.Error(this, "Remove game", "Removed here, but couldn't remove it from Google Drive: " + ex.Message); }
            try { Directory.Delete(AppPaths.GameDir(g.Id), true); } catch { }
        }
        Refresh();
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e) => await SignInAsync();

    /// <summary>
    /// Opens Google's sign-in page in the browser; the user picks an account and allows access,
    /// and Gamyncs picks up the result by itself (no codes to copy).
    /// </summary>
    private async Task<bool> SignInAsync()
    {
        if (!GoogleDrive.IsConfigured)
        {
            XpDialog.Show(this, "Sign in with Google",
                "Google sign-in isn't set up in this copy of Gamyncs yet.\n\n" +
                "The app needs its Google app ID first (see docs/GOOGLE_SETUP.md). Until then, saves are kept on this PC.",
                XpIcon.Warning);
            return false;
        }

        using var cts = new CancellationTokenSource();
        var wait = new XpProgress("Sign in with Google",
            "Google's sign-in page is open in your browser.\n\nPick your account and allow access. Gamyncs continues by itself.");
        wait.Owner = this;
        wait.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        wait.AddCancel(() => cts.Cancel());
        wait.Show();
        try
        {
            var email = await GoogleDrive.Instance.SignInAsync(cts.Token);
            wait.Done();
            BringToFront();
            await SyncLibraryAsync(quiet: false);
            XpDialog.Info(this, "Google Drive", $"Connected as {email}.\n\nYour saves now sync to the \"Gamyncs\" folder in your Google Drive.");
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            wait.Done(); // the user pressed Cancel
            return false;
        }
        catch (OperationCanceledException ex)
        {
            wait.Done();
            BringToFront();
            XpDialog.Info(this, "Sign in", ex.Message.Contains("cancelled")
                ? "Sign-in was cancelled in the browser. Nothing was connected."
                : "Sign-in took too long, so Gamyncs stopped waiting. Try again when you're ready.");
            return false;
        }
        catch (Exception ex)
        {
            wait.Done();
            BringToFront();
            XpDialog.Error(this, "Sign in", ex.Message);
            return false;
        }
        finally { Refresh(); }
    }

    /// <summary>Comes back in front of the browser after sign-in.</summary>
    private void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Topmost = true; Topmost = false;
        Activate();
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e)
    {
        if (!XpDialog.Confirm(this, "Sign out", "Sign out of Google on this PC?\n\nSaves already on this PC stay here. Nothing is deleted from Google Drive.", "Sign out", "Cancel"))
            return;
        await GoogleDrive.Instance.SignOutAsync();
        Refresh();
    }

    private async void SyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (!Sync.Enabled)
        {
            // Lead straight into sign-in instead of a dead end; signing in syncs right away.
            if (XpDialog.Confirm(this, "Sync",
                    "Sign in with Google to sync your saves between your PCs.\n\n" +
                    "Your browser opens. Pick your account and allow access, and Gamyncs continues by itself.",
                    "Sign in with Google", "Cancel"))
                await SignInAsync();
            return;
        }
        await SyncLibraryAsync(quiet: false);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        new SettingsWindow { Owner = this }.ShowDialog();
        Refresh();
    }

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}



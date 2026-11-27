using System.Diagnostics;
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
    public DateTime? LastSyncedUtc { get; init; }
    public string PlayedText => Game.LastPlayedUtc is { } t ? "Last played: " + Fmt.Date(t) : "Not played from Gamyncs on this PC yet";
    public string SyncedText => LastSyncedUtc is { } t ? "Last synced save: " + Fmt.Date(t) : "No saves in Google Drive yet";
    public double IconOpacity => Game.IsLocated ? 1 : 0.45;
}

public partial class MainWindow : XpWindow
{
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Gamyncs {AppInfo.VersionText}";
        ApplyView();
        // No menu when right-clicking empty space (there is no game to act on).
        GamesList.ContextMenuOpening += (_, e) => { if (Selected == null) e.Handled = true; };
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
        var cfg = Config.Current;
        var tiles = cfg.Games.Select(g =>
        {
            var m = SlotService.Load(g.Id);
            var latest = m.Slots.OrderByDescending(s => s.CreatedUtc).FirstOrDefault();
            var synced = m.Slots.Where(s => s.CloudFileId != null).Select(s => (DateTime?)s.CreatedUtc).Max();
            int pending = m.Slots.Count(s => s.CloudFileId == null);
            string status = !g.IsLocated ? "Not set up on this PC"
                : !g.HasSaveDir ? "Save folder not set"
                : latest == null ? "No saves yet"
                : $"Last save: {Fmt.Date(latest.CreatedUtc)}";
            string status2 = !g.IsLocated ? "Double-click to locate it" : latest == null ? "" : pending > 0 && Sync.Enabled ? $"{pending} waiting to upload" : $"on {DeviceLabel(latest)}";
            return new GameTile
            {
                Game = g,
                Icon = (ImageSource?)IconService.LoadBitmap(AppPaths.IconFile(g.Id)) ?? AppIcon,
                Status = status,
                Status2 = status2,
                LastSyncedUtc = synced,
            };
        });

        var byName = StringComparer.CurrentCultureIgnoreCase;
        var list = (cfg.SortMode switch
        {
            "Manual" => tiles.OrderBy(t => ManualIndex(t.Game.Id)).ThenBy(t => t.Name, byName),
            "LastPlayed" => tiles.OrderByDescending(t => t.Game.LastPlayedUtc ?? DateTime.MinValue).ThenBy(t => t.Name, byName),
            "LastSynced" => tiles.OrderByDescending(t => t.LastSyncedUtc ?? DateTime.MinValue).ThenBy(t => t.Name, byName),
            _ => tiles.OrderBy(t => t.Name, byName),
        }).ToList();

        GamesList.ItemsSource = list;
        // Keep the selection across refreshes, but never pick a game on our own.
        GamesList.SelectedItem = list.FirstOrDefault(t => t.Game.Id == selId);
        EmptyHint.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateAccount();
        UpdateSelection();
    }

    /// <summary>This PC's saves always show its current name (even ones made before a rename).</summary>
    private static string DeviceLabel(SaveSlot s) =>
        s.DeviceId == Config.Current.DeviceId ? Config.Current.DeviceName : s.DeviceName;

    private static int ManualIndex(string id)
    {
        int i = Config.Current.ManualOrder.IndexOf(id);
        return i < 0 ? int.MaxValue : i; // games added later go to the end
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
        GameTools.Visibility = g != null ? Visibility.Visible : Visibility.Collapsed;
        DetailsNone.Visibility = g == null ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = g == null ? Visibility.Collapsed : Visibility.Visible;
        if (g == null) return;
        TaskPlay.Visibility = g.IsLocated ? Visibility.Visible : Visibility.Collapsed;
        TaskLocate.Visibility = g.IsLocated ? Visibility.Collapsed : Visibility.Visible;
        var m = SlotService.Load(g.Id);
        DetailsName.Text = g.Name;
        DetailsExe.Text = g.IsLocated ? Path.GetFileName(g.ExePath) : "not found on this PC";
        DetailsExe.ToolTip = g.IsLocated ? g.ExePath + "\n\nDouble-click to open its folder." : "Double-click to choose the game's .exe.";
        DetailsSaves.Text = g.HasSaveDir ? ShortPath(g.SaveDir) : "not set";
        DetailsSaves.ToolTip = g.HasSaveDir ? g.SaveDir + "\n\nDouble-click to open it." : "Double-click to choose the save folder.";
        DetailsCounts.Text =
            $"Autosaves: {SlotService.Autos(m).Count} of {SlotService.MaxAuto}\n" +
            $"Manual saves: {SlotService.Manuals(m).Count} of {SlotService.MaxManual}";
    }

    private static string ShortPath(string p)
    {
        var parts = p.TrimEnd('\\').Split('\\');
        return parts.Length <= 2 ? p : "…\\" + string.Join("\\", parts[^2..]);
    }

    private int _syncs;

    /// <param name="pull">Games whose save lists to fetch from the cloud too (saves made on other PCs).</param>
    private async Task SyncLibraryAsync(bool quiet, IEnumerable<string>? pull = null)
    {
        if (!Sync.Enabled) return;
        StatusLeft.Text = "Syncing…";
        _syncs++;
        StatusBusy.Visibility = Visibility.Visible;
        try
        {
            await Sync.SyncLibraryAsync();
            await Sync.PushPendingAsync();
            if (pull != null) await Sync.SyncGamesAsync(pull);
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

    private ListBoxItem? ItemAt(object source) =>
        source is DependencyObject d ? ItemsControl.ContainerFromElement(GamesList, d) as ListBoxItem : null;

    private static bool IsInScrollBar(object source)
    {
        for (var d = source as Visual; d != null; d = VisualTreeHelper.GetParent(d) as Visual)
            if (d is System.Windows.Controls.Primitives.ScrollBar) return true;
        return false;
    }

    private void Games_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ItemAt(e.OriginalSource) != null) Play_Click(sender, e);
    }

    private void Games_RightDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is { } item) item.IsSelected = true;
        else if (!IsInScrollBar(e.OriginalSource)) GamesList.SelectedItem = null;
    }

    // ---------------- selection, keys ----------------

    private Point _dragStart;
    private GameTile? _dragTile;

    private void Games_LeftDown(object sender, MouseButtonEventArgs e)
    {
        _dragTile = null;
        if (IsInScrollBar(e.OriginalSource)) return;
        var item = ItemAt(e.OriginalSource);
        if (item == null)
        {
            // Click on empty space: nothing selected.
            GamesList.SelectedItem = null;
            GamesList.Focus();
            return;
        }
        _dragStart = e.GetPosition(GamesList);
        _dragTile = item.DataContext as GameTile;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when GamesList.SelectedItem != null:
                GamesList.SelectedItem = null;
                e.Handled = true;
                break;
            case Key.Delete when Selected != null:
                Remove_Click(this, e);
                e.Handled = true;
                break;
            case Key.F5:
                RefreshGame_Click(this, e);
                e.Handled = true;
                break;
            case Key.Enter when Selected != null && GamesList.IsKeyboardFocusWithin:
                Play_Click(this, e);
                e.Handled = true;
                break;
        }
    }

    // ---------------- drag to arrange ----------------

    private int _dropIndex = -1;

    private void Games_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTile == null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(GamesList) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance * 2 &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;
        var tile = _dragTile;
        _dragTile = null;
        try { DragDrop.DoDragDrop(GamesList, new DataObject(typeof(GameTile), tile), DragDropEffects.Move); }
        finally { HideDropMarker(); }
    }

    private bool IsListView => Config.Current.ViewMode == "List";

    private void Games_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(GameTile))) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        var items = GamesList.Items.Cast<GameTile>().ToList();
        var canvas = (Canvas)DropMarker.Parent;
        var target = ItemAt(e.OriginalSource);
        if (target == null)
        {
            // Past the last game: drop at the end.
            _dropIndex = items.Count;
            if (items.Count > 0 && GamesList.ItemContainerGenerator.ContainerFromIndex(items.Count - 1) is ListBoxItem last)
                ShowDropMarker(last, after: true, canvas);
            return;
        }
        var pos = e.GetPosition(target);
        bool after = IsListView ? pos.Y > target.ActualHeight / 2 : pos.X > target.ActualWidth / 2;
        _dropIndex = GamesList.ItemContainerGenerator.IndexFromContainer(target) + (after ? 1 : 0);
        ShowDropMarker(target, after, canvas);
    }

    private void ShowDropMarker(ListBoxItem item, bool after, Canvas canvas)
    {
        // Bounds on the canvas, so the marker also fits games shown smaller or larger.
        var b = item.TransformToVisual(canvas).TransformBounds(new Rect(item.RenderSize));
        if (IsListView)
        {
            DropMarker.Width = b.Width;
            DropMarker.Height = 3;
            Canvas.SetLeft(DropMarker, b.X);
            Canvas.SetTop(DropMarker, (after ? b.Bottom : b.Top) - 1.5);
        }
        else
        {
            DropMarker.Width = 3;
            DropMarker.Height = b.Height;
            Canvas.SetLeft(DropMarker, after ? b.Right + 2 : b.Left - 5);
            Canvas.SetTop(DropMarker, b.Top);
        }
        DropMarker.Visibility = Visibility.Visible;
    }

    private void HideDropMarker() => DropMarker.Visibility = Visibility.Collapsed;

    private void Games_DragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when moving between games; hide only when the pointer really left the list.
        var p = e.GetPosition(GamesList);
        if (p.X < 0 || p.Y < 0 || p.X >= GamesList.ActualWidth || p.Y >= GamesList.ActualHeight) HideDropMarker();
    }

    private void Games_Drop(object sender, DragEventArgs e)
    {
        HideDropMarker();
        if (e.Data.GetData(typeof(GameTile)) is not GameTile moved || _dropIndex < 0) return;
        var order = GamesList.Items.Cast<GameTile>().Select(t => t.Game.Id).ToList();
        int from = order.IndexOf(moved.Game.Id);
        if (from < 0) return;
        int to = _dropIndex > from ? _dropIndex - 1 : _dropIndex;
        _dropIndex = -1;
        order.RemoveAt(from);
        order.Insert(Math.Clamp(to, 0, order.Count), moved.Game.Id);

        // Dragging switches to your own order (starting from whatever order was shown).
        var cfg = Config.Current;
        cfg.ManualOrder = order;
        cfg.SortMode = "Manual";
        Config.Save();
        Refresh();
        GamesList.SelectedItem = GamesList.Items.Cast<GameTile>().FirstOrDefault(t => t.Game.Id == moved.Game.Id);
    }

    // ---------------- sort and view menus ----------------

    private sealed record MenuGroup(IEnumerable<(string Id, string Text)> Options, string Current, Action<string> Pick);

    private void ShowMenu(Button anchor, IEnumerable<(string Id, string Text)> options, string current, Action<string> pick) =>
        ShowMenu(anchor, new MenuGroup(options, current, pick));

    private void ShowMenu(Button anchor, params MenuGroup[] groups)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var grp in groups)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            foreach (var (id, text) in grp.Options)
            {
                var mi = new MenuItem { Header = text, IsChecked = id == grp.Current };
                mi.Click += (_, _) => grp.Pick(id);
                menu.Items.Add(mi);
            }
        }
        menu.IsOpen = true;
    }

    private void Sort_Click(object sender, RoutedEventArgs e) =>
        ShowMenu(SortButton, new[]
        {
            ("Manual", "My order (drag games to arrange)"),
            ("Name", "Name"),
            ("LastPlayed", "Last played"),
            ("LastSynced", "Last synced"),
        }, Config.Current.SortMode, id =>
        {
            var cfg = Config.Current;
            // Starting "My order" keeps the order on screen until you drag something.
            if (id == "Manual" && cfg.ManualOrder.Count == 0)
                cfg.ManualOrder = GamesList.Items.Cast<GameTile>().Select(t => t.Game.Id).ToList();
            cfg.SortMode = id;
            Config.Save();
            Refresh();
        });

    private static readonly (string Id, string Text, double Scale)[] TileSizes =
    {
        ("Small", "Small", 0.8),
        ("Medium", "Medium", 1.0),
        ("Large", "Large", 1.3),
        ("Huge", "Extra large", 1.6),
    };

    private void View_Click(object sender, RoutedEventArgs e) =>
        ShowMenu(ViewButton,
            new MenuGroup(new[]
            {
                ("List", "List"),
                ("Tiles", "Tiles (icon, name and details)"),
                ("Icons", "Icons with names"),
                ("IconsOnly", "Icons only"),
            }, Config.Current.ViewMode, id =>
            {
                Config.Current.ViewMode = id;
                Config.Save();
                ApplyView();
            }),
            new MenuGroup(TileSizes.Select(t => (t.Id, t.Text + " size")), Config.Current.TileSize, SetTileSize));

    private void SetTileSize(string id)
    {
        Config.Current.TileSize = id;
        Config.Save();
        ApplyTileSize();
    }

    private void ApplyTileSize()
    {
        var scale = TileSizes.FirstOrDefault(t => t.Id == Config.Current.TileSize).Scale;
        if (scale <= 0) scale = 1;
        var t = new ScaleTransform(scale, scale);
        t.Freeze();
        Resources["TileScale"] = t;
    }

    /// <summary>Ctrl + mouse wheel over the games changes their size.</summary>
    private void Games_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;
        int i = Array.FindIndex(TileSizes, t => t.Id == Config.Current.TileSize);
        if (i < 0) i = 1;
        i = Math.Clamp(i + (e.Delta > 0 ? 1 : -1), 0, TileSizes.Length - 1);
        if (TileSizes[i].Id != Config.Current.TileSize) SetTileSize(TileSizes[i].Id);
    }

    private void ApplyView()
    {
        var (panel, item, template) = Config.Current.ViewMode switch
        {
            "List" => ("ListPanelTemplate", "ListItem", "ListTemplate"),
            "Icons" => ("WrapPanelTemplate", "IconsItem", "IconsTemplate"),
            "IconsOnly" => ("WrapPanelTemplate", "IconsOnlyItem", "IconsOnlyTemplate"),
            _ => ("WrapPanelTemplate", "TilesItem", "TilesTemplate"),
        };
        GamesList.ItemsPanel = (ItemsPanelTemplate)FindResource(panel);
        GamesList.ItemContainerStyle = (Style)FindResource(item);
        GamesList.ItemTemplate = (DataTemplate)FindResource(template);
        ApplyTileSize();
    }

    // ---------------- details paths ----------------

    private void DetailsExe_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || Selected is not { } g) return;
        e.Handled = true;
        if (!g.IsLocated)
        {
            if (LaunchController.AskLocation(g, this)) _ = SyncLibraryAsync(quiet: true);
            Refresh();
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{g.ExePath}\"") { UseShellExecute = true });
    }

    private void DetailsSaves_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || Selected is not { } g) return;
        e.Handled = true;
        if (!g.HasSaveDir) { Edit_Click(sender, e); return; }
        SlotActions.OpenSaveFolder(this, g);
    }

    /// <summary>
    /// Refresh (F5): saves new progress of the selected game (or all games), re-reads what's on this PC
    /// and fetches the latest saves from the cloud.
    /// </summary>
    private async void RefreshGame_Click(object sender, RoutedEventArgs e)
    {
        var games = Selected is { } g ? new List<GameEntry> { g } : Config.Current.Games.ToList();
        await SaveAndSyncAsync(games);
    }

    private bool _saving;

    private async Task SaveAndSyncAsync(List<GameEntry> games)
    {
        if (_saving) return;
        _saving = true;
        try
        {
            StatusLeft.Text = "Checking for new progress...";
            var saved = await SlotActions.CaptureChangedAsync(games);
            Refresh();
            await SyncLibraryAsync(quiet: false, pull: games.Select(x => x.Id));
            if (saved.Count > 0)
                StatusLeft.Text = "New progress saved: " + string.Join(", ", saved.Select(x => x.Name)) +
                                  (Sync.Enabled && Sync.PendingCount() == 0 ? " (in the cloud)" : " (on this PC)");
        }
        finally { _saving = false; }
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
        if (IconService.SetCustom(dlg.FileName, AppPaths.IconFile(g.Id))) { ShortcutService.Refresh(g); Refresh(); }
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
            // Keep new progress on this PC (it uploads after sign-in), then lead into sign-in instead of a dead end.
            await SaveAndSyncAsync(Config.Current.Games.ToList());
            if (XpDialog.Confirm(this, "Sync",
                    "Sign in with Google to sync your saves between your PCs.\n\n" +
                    "Your browser opens. Pick your account and allow access, and Gamyncs continues by itself.",
                    "Sign in with Google", "Cancel"))
                await SignInAsync();
            return;
        }
        await SaveAndSyncAsync(Config.Current.Games.ToList());
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var nameWas = Config.Current.DeviceName;
        if (new SettingsWindow { Owner = this }.ShowDialog() == true && Config.Current.DeviceName != nameWas)
        {
            // Show the new PC name on this PC's saves, here and (after the upload) on your other PCs.
            SlotService.RenameDevice(Config.Current.DeviceId, Config.Current.DeviceName);
            _ = SyncLibraryAsync(quiet: true);
        }
        Refresh();
    }

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}



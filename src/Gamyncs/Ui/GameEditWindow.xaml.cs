using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Gamyncs.Core;
using Gamyncs.Services;
using Microsoft.Win32;

namespace Gamyncs.Ui;

/// <summary>Add a game, edit it, or locate it on this PC (games synced from another PC).</summary>
public partial class GameEditWindow : XpWindow
{
    private readonly GameEntry _game;
    private readonly bool _isNew;
    private bool _iconChanged;

    public GameEntry Game => _game;

    public GameEditWindow(GameEntry? existing)
    {
        InitializeComponent();
        _isNew = existing == null;
        _game = existing ?? new GameEntry();

        if (_isNew)
        {
            Title = "Add game";
        }
        else
        {
            Title = _game.IsLocated ? $"Edit - {_game.Name}" : $"Locate - {_game.Name}";
            OkButton.Content = "Save";
            ExeBox.Text = _game.ExePath;
            NameBox.Text = _game.Name;
            ArgsBox.Text = _game.Arguments;
            // Synced from another PC: start from that PC's save folder (e.g. %DOCUMENTS%\...).
            SaveBox.Text = _game.SaveDir != "" ? _game.SaveDir : PathTemplates.FromTemplate(_game.SaveDirTemplate);
            DesktopBox.IsChecked = File.Exists(ShortcutService.DesktopPath(_game));
            StartMenuBox.IsChecked = File.Exists(ShortcutService.StartMenuPath(_game));
            ShowIcon();
        }
        Loaded += (_, _) =>
        {
            if (_isNew || !_game.IsLocated) BrowseExe_Click(this, new RoutedEventArgs());
        };
    }

    private void ShowIcon() => IconPreview.Source = IconService.LoadBitmap(AppPaths.IconFile(_game.Id)) ?? AppIcon;

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _game.ExeFileName != "" ? $"Find {_game.ExeFileName}" : "Choose the game's .exe",
            Filter = "Programs (*.exe)|*.exe",
            FileName = _game.ExeFileName,
        };
        if (!string.IsNullOrEmpty(_game.ExePath)) dlg.InitialDirectory = Path.GetDirectoryName(_game.ExePath);
        if (dlg.ShowDialog(this) != true) return;
        SetExe(dlg.FileName);
    }

    private void SetExe(string exe)
    {
        ExeBox.Text = exe;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = SaveLocator.GuessName(exe);
        if (!_iconChanged || _isNew)
        {
            if (IconService.ExtractToPng(exe, AppPaths.IconFile(_game.Id))) ShowIcon();
        }
        if (string.IsNullOrWhiteSpace(SaveBox.Text)) FindAuto(quietIfNone: true);
    }

    private void ChangeIcon_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose an icon (exe, ico or image)",
            Filter = "Icons and images|*.exe;*.ico;*.png;*.jpg;*.jpeg;*.bmp|All files|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        if (IconService.SetCustom(dlg.FileName, AppPaths.IconFile(_game.Id)))
        {
            _iconChanged = true;
            ShowIcon();
        }
        else XpDialog.Error(this, "Change icon", "Couldn't read an icon from that file.");
    }

    private void BrowseSave_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the folder where the game keeps its saves" };
        if (Directory.Exists(SaveBox.Text)) dlg.InitialDirectory = SaveBox.Text;
        else dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (dlg.ShowDialog(this) == true) SaveBox.Text = dlg.FolderName;
    }

    private void SaveBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var p = SaveBox.Text.Trim();
        if (p == "") { SaveInfo.Text = "Not set yet. Use the buttons below to find it."; return; }
        if (!Directory.Exists(p)) { SaveInfo.Text = "This folder doesn't exist yet (fine if the game hasn't saved on this PC)."; return; }
        var (size, count) = SaveArchiver.Measure(p);
        SaveInfo.Text = $"{count} file(s), {Fmt.Size(size)}.";
    }

    private void FindAuto_Click(object sender, RoutedEventArgs e) => FindAuto(quietIfNone: false);

    private void FindAuto(bool quietIfNone)
    {
        var exe = ExeBox.Text;
        if (!File.Exists(exe)) { XpDialog.Info(this, "Find save folder", "Choose the game's exe first."); return; }
        List<SaveCandidate> found;
        using (new WaitCursor()) found = SaveLocator.FindCandidates(exe, NameBox.Text);
        ShowCandidates(found, found.Count > 0
            ? (found.Count == 1 ? "Found a save folder:" : "Found these possible save folders (best match first):")
            : null);
        if (found.Count == 0 && !quietIfNone)
            XpDialog.Show(this, "Find save folder",
                "Couldn't find the save folder automatically.\n\nTry \"Find by playing\": start the game, save once, and quit. " +
                "Gamyncs will see which folder changed.", XpIcon.Info);
    }

    private void ShowCandidates(List<SaveCandidate> list, string? title)
    {
        if (list.Count == 0) { FoundPanel.Visibility = Visibility.Collapsed; return; }
        FoundTitle.Text = title ?? "";
        Candidates.ItemsSource = list.Select(c => new CandidateRow(c)).ToList();
        Candidates.SelectedIndex = 0;
        FoundPanel.Visibility = Visibility.Visible;
    }

    private void UseCandidate_Click(object sender, RoutedEventArgs e)
    {
        if (Candidates.SelectedItem is CandidateRow c)
        {
            SaveBox.Text = c.Path;
            FoundPanel.Visibility = Visibility.Collapsed;
        }
    }

    private static CandidateRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as CandidateRow;

    private void OpenCandidate_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } r) return;
        if (!Directory.Exists(r.Path)) { XpDialog.Info(this, "Open folder", "This folder doesn't exist anymore."); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{r.Path}\"") { UseShellExecute = true });
    }

    private void CopyCandidate_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } r || sender is not Button b) return;
        try { Clipboard.SetText(r.Path); }
        catch { XpDialog.Info(this, "Copy path", "Couldn't reach the clipboard. Try again."); return; }
        b.Content = "Copied";
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) => { t.Stop(); b.Content = "Copy path"; };
        t.Start();
    }

    /// <summary>One row in the found save folders list, with the folder's total size.</summary>
    private sealed class CandidateRow
    {
        public CandidateRow(SaveCandidate c)
        {
            Path = c.Path; Reason = c.Reason; FileCount = c.FileCount;
            // Whole folder, subfolders included, so the count and size describe the same files.
            long size = 0;
            try { (size, var count) = SaveArchiver.Measure(c.Path); if (count > 0) FileCount = count; } catch { }
            SizeText = Fmt.Size(size);
        }
        public string Path { get; }
        public string Reason { get; }
        public int FileCount { get; }
        public string SizeText { get; }
    }

    private void FindPlaying_Click(object sender, RoutedEventArgs e)
    {
        var exe = ExeBox.Text;
        if (!File.Exists(exe)) { XpDialog.Info(this, "Find by playing", "Choose the game's exe first."); return; }
        var temp = new GameEntry { ExePath = exe, Arguments = ArgsBox.Text, Name = NameBox.Text };
        var w = new FindByPlayingWindow(temp) { Owner = this };
        if (w.ShowDialog() == true && w.Results.Count > 0)
            ShowCandidates(w.Results, "These folders changed while you played (best match first):");
        else if (w.Finished)
            XpDialog.Info(this, "Find by playing", "No save files changed while the game was running. Make sure you save in the game before quitting, then try again.");
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        var name = string.IsNullOrWhiteSpace(NameBox.Text) ? "" : NameBox.Text.Trim();
        var r = XpDialog.Show(this, "Where are my saves?",
            "Most games save in one of these places:\n\n" +
            "  • Documents\\My Games\\<game>\n  • Documents\\<publisher or game>\n  • C:\\Users\\<you>\\Saved Games\n" +
            "  • AppData\\Local, AppData\\LocalLow or AppData\\Roaming\\<publisher or game>\n" +
            "  • Steam\\userdata\\<id>\\<game id>\\remote\n  • A \"save\" folder inside the game's own folder\n\n" +
            "Tip: type %appdata% in the File Explorer address bar to open AppData.\n\n" +
            "PCGamingWiki lists the exact save folder for thousands of games.",
            XpIcon.Info, "Open PCGamingWiki", "Close");
        if (r == 0)
            Process.Start(new ProcessStartInfo("https://www.pcgamingwiki.com/w/index.php?search=" + Uri.EscapeDataString(name)) { UseShellExecute = true });
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var exe = ExeBox.Text.Trim();
        var name = NameBox.Text.Trim();
        var save = SaveBox.Text.Trim().TrimEnd('\\');
        if (!File.Exists(exe)) { XpDialog.Info(this, Title, "Choose the game's exe."); return; }
        if (name == "") { XpDialog.Info(this, Title, "Give the game a name."); return; }
        if (save == "")
        {
            XpDialog.Info(this, Title, "Set the save folder first. Without it Gamyncs can't sync this game.");
            return;
        }
        var bad = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Path.GetPathRoot(save) ?? "",
        };
        if (bad.Any(b => b.TrimEnd('\\').Equals(save, StringComparison.OrdinalIgnoreCase)))
        {
            XpDialog.Show(this, Title, "That folder is too broad (it holds much more than one game's saves). Pick the game's own save folder.", XpIcon.Warning);
            return;
        }

        bool saveDirChanged = !string.Equals(_game.SaveDir, save, StringComparison.OrdinalIgnoreCase);
        _game.ExePath = exe;
        _game.ExeFileName = Path.GetFileName(exe);
        _game.Name = name;
        _game.Arguments = ArgsBox.Text.Trim();
        _game.SaveDir = save;
        _game.SaveDirTemplate = PathTemplates.ToTemplate(save);
        if (saveDirChanged) Config.Current.LastSyncedHash.Remove(_game.Id);

        if (_isNew) Config.Current.Games.Add(_game);
        Config.Save();

        try
        {
            if (DesktopBox.IsChecked == true) ShortcutService.CreateDesktop(_game);
            else if (File.Exists(ShortcutService.DesktopPath(_game))) File.Delete(ShortcutService.DesktopPath(_game));
            if (StartMenuBox.IsChecked == true) ShortcutService.CreateStartMenu(_game);
            else if (File.Exists(ShortcutService.StartMenuPath(_game))) File.Delete(ShortcutService.StartMenuPath(_game));
        }
        catch (Exception ex) { XpDialog.Error(this, "Shortcuts", "The game was saved, but a shortcut couldn't be created: " + ex.Message); }

        DialogResult = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        // Cancelled "Add game": remove the icon we extracted.
        if (_isNew && DialogResult != true)
            try { Directory.Delete(AppPaths.GameDir(_game.Id), true); } catch { }
    }
}

internal sealed class WaitCursor : IDisposable
{
    private readonly System.Windows.Input.Cursor? _old = System.Windows.Input.Mouse.OverrideCursor;
    public WaitCursor() => System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
    public void Dispose() => System.Windows.Input.Mouse.OverrideCursor = _old;
}

/// <summary>Runs the game while watching the usual save places, then lists folders that changed.</summary>
public sealed class FindByPlayingWindow : XpWindow
{
    private readonly GameEntry _game;
    private readonly TextBlock _text;
    private readonly Button _done;
    private SaveWatcher? _watcher;
    private CancellationTokenSource? _cts;

    private bool _closed;
    public List<SaveCandidate> Results { get; private set; } = new();
    public bool Finished { get; private set; }

    public FindByPlayingWindow(GameEntry game)
    {
        _game = game;
        Title = "Find by playing";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "1. Click Start game.\n2. In the game, save once (or let it autosave).\n3. Quit the game.\n\n" +
                   "Gamyncs will list the folders that changed. Nothing is uploaded or changed during this step.",
        };
        var start = new Button { Content = "Start game", IsDefault = true, MinWidth = 100 };
        _done = new Button { Content = "I've saved and quit", Margin = new Thickness(6, 0, 0, 0), MinWidth = 140, IsEnabled = false };
        var cancel = new Button { Content = "Cancel", Margin = new Thickness(6, 0, 0, 0), IsCancel = true };
        start.Click += async (_, _) =>
        {
            start.IsEnabled = false;
            _done.IsEnabled = true;
            await RunAsync();
        };
        _done.Click += (_, _) => _cts?.Cancel();
        cancel.Click += (_, _) => { _cts?.Cancel(); DialogResult = false; };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(start); buttons.Children.Add(_done); buttons.Children.Add(cancel);
        var root = new StackPanel { Margin = new Thickness(14) };
        root.Children.Add(_text); root.Children.Add(buttons);
        Content = root;
        Closed += (_, _) => { _closed = true; _watcher?.Dispose(); _cts?.Cancel(); };
    }

    private async Task RunAsync()
    {
        _watcher = new SaveWatcher(Path.GetDirectoryName(_game.ExePath)!);
        _cts = new CancellationTokenSource();
        try
        {
            var proc = GameProcess.Start(_game);
            _text.Text = $"Playing {_game.Name}…\n\nSave in the game, then quit. This window continues by itself when the game closes, " +
                         "or click \"I've saved and quit\".";
            try { await GameProcess.WaitForGameToCloseAsync(_game, proc, _cts.Token); }
            catch (OperationCanceledException) { }
            await Task.Delay(1500); // let the last writes land
            Results = _watcher.Results();
            Finished = true;
            if (!_closed) DialogResult = true;
        }
        catch (Exception ex)
        {
            XpDialog.Error(this, "Find by playing", "Could not start the game: " + ex.Message);
            if (!_closed) DialogResult = false;
        }
        finally
        {
            _watcher?.Dispose();
            _watcher = null;
        }
    }
}


using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gamyncs.Core;
using Gamyncs.Services;

namespace Gamyncs.Ui;

public sealed class SlotRow
{
    public int Index { get; init; }
    public SaveSlot? Slot { get; init; }
    public bool IsLatest { get; init; }
    public string Number => (Index + 1).ToString();
    public string Title => Slot == null ? "(Empty slot)"
        : string.IsNullOrEmpty(Slot.Label) ? (Slot.Kind == SlotKind.Auto ? "Autosave" : "Manual save") : Slot.Label;
    public string Device => Slot?.DeviceName ?? "";
    public string DateText => Slot == null ? "" : Fmt.Date(Slot.CreatedUtc);
    public string SizeText => Slot == null ? "" : Fmt.Size(Slot.SizeBytes);
    public string CloudText => Slot == null ? "" : Slot.CloudFileId != null ? "In cloud" : "Waiting to upload";
    public FontWeight Weight => Slot == null ? FontWeights.Normal : FontWeights.Bold;
    public double TextOpacity => Slot == null ? 0.55 : 1;
}

/// <summary>Autosaves (7, rolling) or manual saves (7 fixed slots) for one game.</summary>
public partial class SavesWindow : XpWindow
{
    private readonly GameEntry _game;
    private readonly SlotKind _kind;

    public SavesWindow(GameEntry game, SlotKind kind)
    {
        InitializeComponent();
        _game = game;
        _kind = kind;
        GameIcon.Source = (ImageSource?)IconService.LoadBitmap(AppPaths.IconFile(game.Id)) ?? AppIcon;

        if (kind == SlotKind.Auto)
        {
            Title = $"Autosaves - {game.Name}";
            Heading.Text = $"{game.Name} - Autosaves";
            SubHeading.Text = "A new autosave is made every time you finish playing. Only the newest 7 are kept.";
            UploadButton.Visibility = Visibility.Collapsed;
            MenuUpload.Visibility = Visibility.Collapsed;
        }
        else
        {
            Title = $"Manual saves - {game.Name}";
            Heading.Text = $"{game.Name} - Manual saves";
            SubHeading.Text = "7 slots that are never removed automatically. Upload your current save into any slot.";
            ToManualButton.Visibility = Visibility.Collapsed;
            MenuToManual.Visibility = Visibility.Collapsed;
        }
        Loaded += async (_, _) => await RefreshAsync(syncFirst: true);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F5) { e.Handled = true; Refresh_Click(this, e); } };
    }

    private bool _refreshing;

    /// <summary>Shows the small loading bar beside the status text while Gamyncs syncs.</summary>
    private void Busy(bool on) => StatusBusy.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        _refreshing = true;
        RefreshButton.IsEnabled = false;
        try
        {
            await RefreshAsync(syncFirst: true);
            if (Sync.Enabled && Status.Text == "") Status.Text = "Up to date.";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            _refreshing = false;
        }
    }

    private async Task RefreshAsync(bool syncFirst)
    {
        if (syncFirst && Sync.Enabled)
        {
            Status.Text = "Syncing…";
            Busy(true);
            try { await Sync.SyncGameAsync(_game.Id); Status.Text = ""; }
            catch (Exception ex) { Status.Text = "Offline - showing saves on this PC. (" + ex.Message + ")"; }
            finally { Busy(false); }
        }
        else if (!Sync.Enabled) Status.Text = "Not signed in to Google - saves are only on this PC.";

        var selectedIndex = Math.Max(0, Rows.SelectedIndex);
        var m = SlotService.Load(_game.Id);
        var list = _kind == SlotKind.Auto ? SlotService.Autos(m) : SlotService.Manuals(m);
        int max = _kind == SlotKind.Auto ? SlotService.MaxAuto : SlotService.MaxManual;
        var rows = new List<SlotRow>();
        for (int i = 0; i < max; i++)
            rows.Add(new SlotRow { Index = i, Slot = i < list.Count ? list[i] : null, IsLatest = i == 0 && list.Count > 0 });
        Rows.ItemsSource = rows;
        Rows.SelectedIndex = Math.Min(selectedIndex, rows.Count - 1);
        UpdateButtons();
    }

    private SlotRow? Selected => Rows.SelectedItem as SlotRow;

    private void UpdateButtons()
    {
        bool has = Selected?.Slot != null;
        LoadButton.IsEnabled = RenameButton.IsEnabled = DeleteButton.IsEnabled = ToManualButton.IsEnabled = has;
        MenuLoad.IsEnabled = MenuRename.IsEnabled = MenuDelete.IsEnabled = MenuToManual.IsEnabled = has;
        UploadButton.IsEnabled = MenuUpload.IsEnabled = _game.HasSaveDir;
        UploadButton.Content = Selected?.Slot != null ? "Upload current save (replace)" : "Upload current save";
    }

    private void Rows_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void Rows_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Selected?.Slot != null) Load_Click(sender, e);
        else if (_kind == SlotKind.Manual) Upload_Click(sender, e);
    }

    private void Rows_RightDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Rows, d) is ListBoxItem item)
            item.IsSelected = true;
    }

    private async void Upload_Click(object sender, RoutedEventArgs e)
    {
        if (_kind != SlotKind.Manual) return;
        string? replaceId = Selected?.Slot?.Id;
        if (replaceId != null)
        {
            if (!XpDialog.Confirm(this, "Upload current save",
                    $"Replace manual slot {Selected!.Number} with your current save?\n\n{SlotActions.Describe(Selected.Slot!)}",
                    "Replace", "Cancel")) return;
        }
        else if (!SlotActions.PickManualToReplace(this, _game, out replaceId)) return;

        var label = XpDialog.Input(this, "Name this save", "Optional name (e.g. \"Before final mission\"):", "");
        if (label == null) return;
        Status.Text = "Saving…";
        Busy(true);
        try
        {
            await Task.Run(() => SlotService.Capture(_game, SlotKind.Manual, label, replaceId));
            if (Sync.Enabled)
            {
                Status.Text = "Syncing…";
                try { await Sync.SyncGameAsync(_game.Id); Status.Text = "Synced."; }
                catch (Exception ex) { Status.Text = "Saved on this PC; upload will retry later. (" + ex.Message + ")"; }
            }
            else Status.Text = "Saved on this PC.";
            Busy(false);
            await RefreshAsync(false);
        }
        catch (Exception ex)
        {
            Busy(false);
            Status.Text = "";
            XpDialog.Error(this, "Upload current save", ex.Message);
        }
    }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        var slot = Selected?.Slot;
        if (slot == null) return;
        if (await SlotActions.LoadAsync(this, _game, slot))
        {
            Status.Text = "Loaded. Start the game to continue from this save.";
            await RefreshAsync(false);
        }
    }

    private async void ToManual_Click(object sender, RoutedEventArgs e)
    {
        var slot = Selected?.Slot;
        if (slot == null) return;
        if (await SlotActions.MoveToManualAsync(this, _game, slot))
            Status.Text = "Copied to manual saves. The autosave is still here too.";
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        var slot = Selected?.Slot;
        if (slot != null && SlotActions.Rename(this, _game, slot)) await RefreshAsync(false);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var slot = Selected?.Slot;
        if (slot != null && SlotActions.Delete(this, _game, slot)) await RefreshAsync(false);
    }

    private void Folder_Click(object sender, RoutedEventArgs e) => SlotActions.OpenSaveFolder(this, _game);
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gamyncs.Core;
using Gamyncs.Services;

namespace Gamyncs.Ui;

public partial class SavePickerWindow : XpWindow
{
    private readonly LaunchPlan _plan;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _secondsLeft;
    private bool _countdown;
    private bool _settingSelection;

    public PickRow? Chosen { get; private set; }

    public SavePickerWindow(LaunchPlan plan)
    {
        InitializeComponent();
        _plan = plan;
        var game = plan.Game;
        Title = $"{game.Name} - Gamyncs";
        GameName.Text = game.Name;
        GameIcon.Source = (ImageSource?)IconService.LoadBitmap(AppPaths.IconFile(game.Id)) ?? AppIcon;
        DontAsk.IsChecked = !game.AskBeforeLaunch;
        ConflictBar.Visibility = plan.Conflict ? Visibility.Visible : Visibility.Collapsed;
        OfflineBar.Visibility = plan.Offline ? Visibility.Visible : Visibility.Collapsed;

        LoadRows(plan.Default);

        _secondsLeft = Math.Max(1, Config.Current.CountdownSeconds);
        _countdown = !plan.Conflict;
        UpdatePlayText();
        _timer.Tick += (_, _) =>
        {
            if (!_countdown) return;
            _secondsLeft--;
            UpdatePlayText();
            if (_secondsLeft <= 0) Play();
        };
        if (_countdown) _timer.Start();

        // Any interaction stops the countdown so the user can take their time.
        PreviewMouseDown += (_, _) => StopCountdown();
        PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter) StopCountdown(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void LoadRows(PickRow? select)
    {
        _settingSelection = true;
        Rows.ItemsSource = null;
        Rows.ItemsSource = _plan.Rows;
        Rows.SelectedItem = select ?? _plan.Rows.FirstOrDefault();
        _settingSelection = false;
    }

    private void StopCountdown()
    {
        if (!_countdown) return;
        _countdown = false;
        _timer.Stop();
        UpdatePlayText();
    }

    private void UpdatePlayText() =>
        PlayText.Text = _countdown ? $"Play ({_secondsLeft})" : "Play";

    private void Play()
    {
        _timer.Stop();
        Chosen = Rows.SelectedItem as PickRow;
        if (Chosen == null && Rows.Items.Count > 0) return; // nothing selected; empty list = play current files
        var game = Config.Game(_plan.Game.Id);
        if (game != null && game.AskBeforeLaunch == (DontAsk.IsChecked == true))
        {
            game.AskBeforeLaunch = DontAsk.IsChecked != true;
            Config.Save();
        }
        DialogResult = true;
    }

    private void Play_Click(object sender, RoutedEventArgs e) => Play();
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Rows_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_settingSelection) StopCountdown();
    }

    private void Rows_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Rows.SelectedItem != null) Play();
    }

    private void Rows_RightDown(object sender, MouseButtonEventArgs e)
    {
        // select the row under the mouse before the menu opens
        if (e.OriginalSource is DependencyObject d)
        {
            var item = ItemsControl.ContainerFromElement(Rows, d) as ListBoxItem;
            if (item != null) item.IsSelected = true;
        }
        var row = Rows.SelectedItem as PickRow;
        bool isSlot = row?.Slot != null;
        MenuManual.Header = isSlot ? "Move to manual save" : "Save to manual save";
        MenuRename.IsEnabled = isSlot;
        MenuDelete.IsEnabled = isSlot;
    }

    private PickRow? Selected => Rows.SelectedItem as PickRow;

    private void MenuLoad_Click(object sender, RoutedEventArgs e) => Play();

    private async void MenuManual_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row == null) return;
        var game = _plan.Game;
        if (row.Slot != null)
        {
            if (await SlotActions.MoveToManualAsync(this, game, row.Slot))
                XpDialog.Info(this, "Manual save", "Copied to your manual saves. The autosave is still here too.");
        }
        else
        {
            if (!SlotActions.PickManualToReplace(this, game, out var replaceId)) return;
            try
            {
                await Task.Run(() => SlotService.Capture(game, SlotKind.Manual, "", replaceId));
                SlotActions.BackgroundSync(game.Id);
                XpDialog.Info(this, "Manual save", "Your current files were saved as a manual save.");
            }
            catch (Exception ex) { XpDialog.Error(this, "Manual save", ex.Message); }
        }
    }

    private void MenuRename_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row?.Slot == null) return;
        if (SlotActions.Rename(this, _plan.Game, row.Slot))
        {
            var updated = SlotService.Load(_plan.Game.Id).Slots.FirstOrDefault(s => s.Id == row.Slot.Id);
            if (updated != null) row.Slot.Label = updated.Label;
            var idx = _plan.Rows.IndexOf(row);
            _plan.Rows[idx] = new PickRow
            {
                Slot = row.Slot, Source = row.Source, Device = row.Device, WhenUtc = row.WhenUtc, Size = row.Size,
                Label = row.Slot.Label, IsLatest = row.IsLatest, InCloud = row.InCloud,
            };
            LoadRows(_plan.Rows[idx]);
        }
    }

    private void MenuDelete_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row?.Slot == null) return;
        if (!SlotActions.Delete(this, _plan.Game, row.Slot)) return;
        _plan.Rows.Remove(row);
        foreach (var r in _plan.Rows) r.IsLatest = false;
        if (_plan.Rows.Count > 0) _plan.Rows[0].IsLatest = true;
        LoadRows(_plan.Rows.FirstOrDefault());
    }

    private void MenuFolder_Click(object sender, RoutedEventArgs e) => SlotActions.OpenSaveFolder(this, _plan.Game);
}


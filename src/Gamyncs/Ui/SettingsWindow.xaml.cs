using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Gamyncs.Core;
using Gamyncs.Services;

namespace Gamyncs.Ui;

public partial class SettingsWindow : XpWindow
{
    public SettingsWindow()
    {
        InitializeComponent();
        var cfg = Config.Current;
        DeviceBox.Text = cfg.DeviceName;
        AutostartBox.IsChecked = AutostartService.IsEnabled();
        CloseToTrayBox.IsChecked = cfg.CloseToTray;
        CountdownBox.Text = cfg.CountdownSeconds.ToString();
        PickerBox.IsChecked = cfg.Games.Count == 0 || cfg.Games.Any(g => g.AskBeforeLaunch);
        DataBox.Text = AppPaths.Root;

        _themeWas = ThemeService.Current;
        foreach (var (id, name) in ThemeService.All)
        {
            var rb = new System.Windows.Controls.RadioButton
            {
                Content = name, GroupName = "theme", IsChecked = id == _themeWas, Margin = new Thickness(0, 2, 16, 4), Tag = id,
            };
            rb.Checked += (_, _) => ThemeService.Apply(id); // live preview
            ThemePanel.Children.Add(rb);
        }
        Closed += (_, _) => { if (DialogResult != true && ThemeService.Current != _themeWas) ThemeService.Apply(_themeWas); };
    }

    private readonly string _themeWas;

    private void Countdown_Wheel(object sender, MouseWheelEventArgs e)
    {
        int.TryParse(CountdownBox.Text, out var v);
        v = Math.Clamp(v + (e.Delta > 0 ? 1 : -1), 1, 30);
        CountdownBox.Text = v.ToString();
        e.Handled = true;
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.Root}\"") { UseShellExecute = true });

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var cfg = Config.Current;
        var name = DeviceBox.Text.Trim();
        if (name != "") cfg.DeviceName = name;
        if (int.TryParse(CountdownBox.Text, out var secs)) cfg.CountdownSeconds = Math.Clamp(secs, 1, 30);
        bool picker = PickerBox.IsChecked == true;
        bool pickerWas = cfg.Games.Count == 0 || cfg.Games.Any(g => g.AskBeforeLaunch);
        if (picker != pickerWas) foreach (var g in cfg.Games) g.AskBeforeLaunch = picker;

        bool autostart = AutostartBox.IsChecked == true;
        try { AutostartService.Set(autostart); }
        catch (Exception ex) { XpDialog.Error(this, "Settings", "Couldn't change the startup setting: " + ex.Message); }
        cfg.StartWithWindows = autostart;
        cfg.CloseToTray = CloseToTrayBox.IsChecked == true;
        TrayHost.Current?.SetVisible(cfg.ShowsTrayIcon);
        cfg.Theme = ThemeService.Current;
        Config.Save();
        DialogResult = true;
    }
}

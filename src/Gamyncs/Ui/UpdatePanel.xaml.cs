using System.Windows;
using System.Windows.Controls;
using Gamyncs.Services;

namespace Gamyncs.Ui;

/// <summary>
/// Check for Updates: the first click checks GitHub, the second ("Update now") downloads the
/// new version, installs it and restarts Gamyncs. Shared by the About and Settings windows.
/// </summary>
public partial class UpdatePanel : UserControl
{
    private UpdateInfo? _update;
    private bool _working;

    public UpdatePanel()
    {
        InitializeComponent();
        UpdateStatus.Text = $"You have version {AppInfo.VersionText}.";
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _working = true;
        UpdateButton.IsEnabled = false;
        try
        {
            if (_update == null)
            {
                UpdateStatus.Text = "Checking…";
                CheckBusy.Visibility = Visibility.Visible;
                try { _update = await UpdateService.CheckAsync(); }
                finally { CheckBusy.Visibility = Visibility.Collapsed; }
                if (_update == null)
                {
                    UpdateStatus.Text = $"You're up to date (version {AppInfo.VersionText}).";
                    return;
                }
                UpdateStatus.Text = $"Version {_update.Version.Major}.{_update.Version.Minor}.{Math.Max(_update.Version.Build, 0)} is available.";
                UpdateButton.Content = "Update now";
                return;
            }

            // One click: download, replace, restart.
            UpdateStatus.Text = "Downloading update…";
            UpdateProgress.Visibility = Visibility.Visible;
            var progress = new Progress<int>(p => UpdateProgress.Value = p);
            await UpdateService.InstallAsync(_update, progress);
            UpdateStatus.Text = "Restarting Gamyncs…";
            ((App)Application.Current).ExitApp();
        }
        catch (Exception ex)
        {
            UpdateStatus.Text = "Couldn't check for updates: " + ex.Message;
            UpdateProgress.Visibility = Visibility.Collapsed;
        }
        finally
        {
            _working = false;
            UpdateButton.IsEnabled = true;
        }
    }
}

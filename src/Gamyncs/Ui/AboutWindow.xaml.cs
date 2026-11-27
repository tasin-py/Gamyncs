using System.Diagnostics;
using System.Windows;
using Gamyncs.Services;

namespace Gamyncs.Ui;

public partial class AboutWindow : XpWindow
{
    private UpdateInfo? _update;
    private bool _working;

    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = "Version " + AppInfo.VersionText;
        DescText.Text = AppInfo.Description;
        AuthorLink.Content = $"{AppInfo.Author} ({AppInfo.AuthorGitHubUrl})";
        RepoLink.Content = AppInfo.RepoUrl;
        LicenseText.Text = $"{AppInfo.License}. Credits: Tasin (design and development). Save-location tips from PCGamingWiki.";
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
                _update = await UpdateService.CheckAsync();
                if (_update == null)
                {
                    UpdateStatus.Text = $"You're up to date (version {AppInfo.VersionText}).";
                    return;
                }
                UpdateStatus.Text = $"Version {_update.Version} is available.";
                UpdateButton.Content = "Update now";
                return;
            }

            // one click: download, replace, restart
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

    private static void Open(string url)
    {
        if (url.StartsWith("http")) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void Coffee_Click(object sender, RoutedEventArgs e) => Open(AppInfo.BuyMeACoffeeUrl);
    private void Author_Click(object sender, RoutedEventArgs e) => Open(AppInfo.AuthorGitHubUrl);
    private void Repo_Click(object sender, RoutedEventArgs e) => Open(AppInfo.RepoUrl);
    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}

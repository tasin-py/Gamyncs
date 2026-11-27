using System.Diagnostics;
using System.Windows;
using Gamyncs.Services;

namespace Gamyncs.Ui;

public partial class AboutWindow : XpWindow
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = "Version " + AppInfo.VersionText;
        DescText.Text = AppInfo.Description;
        AuthorLink.Content = $"{AppInfo.Author} ({AppInfo.AuthorGitHubUrl})";
        RepoLink.Content = AppInfo.RepoUrl;
        LicenseText.Text = $"{AppInfo.License}. Credits: Tasin (design and development). Save-location tips from PCGamingWiki.";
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

using Gamyncs.Core;
using Gamyncs.Services;
using WinForms = System.Windows.Forms;

namespace Gamyncs.Ui;

/// <summary>
/// System-tray icon. Shown when "Start with Windows" or "Close to tray" is on. Its only background job is
/// uploading saves that could not be uploaded earlier (e.g. you were offline), every 10 minutes.
/// </summary>
public sealed class TrayHost : IDisposable
{
    public static TrayHost? Current { get; private set; }

    private readonly WinForms.NotifyIcon _icon;
    private readonly System.Threading.Timer _timer;
    private int _busy;

    public TrayHost(Action open, Action exit)
    {
        Current = this;
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Open Gamyncs", null, (_, _) => open());
        menu.Items.Add("Sync now", null, async (_, _) =>
        {
            if (!Sync.Enabled) { open(); return; } // signed out: open Gamyncs, where "Sign in with Google" is
            await SlotActions.CaptureChangedAsync(Config.Current.Games); // progress from playing outside Gamyncs
            await PushPendingAsync(showResult: true);
        });
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());

        System.Drawing.Icon? ico = null;
        try { ico = System.Drawing.Icon.ExtractAssociatedIcon(AppPaths.ExePath); } catch { }
        _icon = new WinForms.NotifyIcon
        {
            Icon = ico ?? System.Drawing.SystemIcons.Application,
            Text = "Gamyncs",
            ContextMenuStrip = menu,
            Visible = Config.Current.ShowsTrayIcon,
        };
        _icon.DoubleClick += (_, _) => open();

        _timer = new System.Threading.Timer(async _ => await PushPendingAsync(false), null,
            TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10));
    }

    public void SetVisible(bool visible) => _icon.Visible = visible;

    private async Task PushPendingAsync(bool showResult)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            if (!Sync.Enabled) return;
            var n = await Sync.PushPendingAsync();
            if (showResult)
                _icon.ShowBalloonTip(3000, "Gamyncs", n == 0 ? "Everything is already synced." : $"Synced {n} game(s).", WinForms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Write("Background sync: " + ex.Message);
            if (showResult) _icon.ShowBalloonTip(3000, "Gamyncs", "Could not sync: " + ex.Message, WinForms.ToolTipIcon.Warning);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
            Native.TrimMemory();
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        Current = null;
    }
}

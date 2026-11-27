using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Gamyncs.Ui;

/// <summary>Window with the classic flat XP blue frame.</summary>
public class XpWindow : Window
{
    public static readonly RoutedUICommand ToggleMaximizeCommand = new("Maximize", "ToggleMaximize", typeof(XpWindow));

    private static ImageSource? _appIcon;
    public static ImageSource AppIcon => _appIcon ??= LoadAppIcon();

    private static ImageSource LoadAppIcon()
    {
        var img = new BitmapImage(new Uri("pack://application:,,,/Assets/gamyncs.png"));
        img.Freeze();
        return img;
    }

    public XpWindow()
    {
        SetResourceReference(StyleProperty, "XpWindowStyle");
        Icon = AppIcon;
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => Close()));
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new CommandBinding(ToggleMaximizeCommand, (_, _) =>
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        }));
    }

    // With a custom frame (WindowChrome), windows that size themselves to their content are first
    // sized including the old Windows border, which then shows as a black strip on the right and
    // bottom. Measuring again once the content is on screen makes the window fit exactly.
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (SizeToContent != SizeToContent.Manual) InvalidateMeasure();
    }

    // The frame is drawn square (WPF can't make the area outside a rounded corner see-through without
    // costly per-pixel transparency, so rounded corners showed black). On Windows 11 the system rounds
    // the window cleanly instead; Windows 10 keeps square corners.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // The custom frame is attached by now: size the window again before it is first drawn, so it
        // never opens with room for the old Windows border (seen as a brief black strip).
        if (SizeToContent != SizeToContent.Manual)
        {
            var mode = SizeToContent;
            SizeToContent = SizeToContent.Manual;
            SizeToContent = mode;
        }
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
        }
        catch { /* older Windows: no-op */ }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

public enum XpIcon { None, Info, Warning, Question, Error }

/// <summary>XP-style message boxes, input boxes and pick-one lists built in code.</summary>
public static class XpDialog
{
    public static int Show(Window? owner, string title, string text, XpIcon icon, params string[] buttons)
    {
        if (buttons.Length == 0) buttons = new[] { "OK" };
        int result = -1;
        var w = NewDialog(owner, title);

        var root = new DockPanel { Margin = new Thickness(14, 14, 14, 10), LastChildFill = true };
        var buttonRow = ButtonRow(buttons, i => { result = i; w.Close(); });
        DockPanel.SetDock(buttonRow, Dock.Bottom);
        root.Children.Add(buttonRow);

        var body = new DockPanel();
        var ic = IconVisual(icon);
        if (ic != null) { DockPanel.SetDock(ic, Dock.Left); body.Children.Add(ic); }
        body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(body);

        w.Content = root;
        w.ShowDialog();
        return result;
    }

    public static void Info(Window? owner, string title, string text) => Show(owner, title, text, XpIcon.Info, "OK");
    public static void Error(Window? owner, string title, string text) => Show(owner, title, text, XpIcon.Error, "OK");
    public static bool Confirm(Window? owner, string title, string text, string yes = "Yes", string no = "No") =>
        Show(owner, title, text, XpIcon.Question, yes, no) == 0;

    public static string? Input(Window? owner, string title, string prompt, string initial = "")
    {
        string? result = null;
        var w = NewDialog(owner, title);
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 0), Width = 300 };
        var root = new DockPanel { Margin = new Thickness(14, 14, 14, 10) };
        var buttons = ButtonRow(new[] { "OK", "Cancel" }, i => { if (i == 0) result = box.Text.Trim(); w.Close(); });
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 });
        stack.Children.Add(box);
        root.Children.Add(stack);
        w.Content = root;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { result = box.Text.Trim(); w.Close(); } };
        w.ShowDialog();
        return result;
    }

    /// <summary>Lets the user pick one row. Returns its index or -1.</summary>
    public static int Choose(Window? owner, string title, string prompt, IList<string> items, string okText = "OK")
    {
        int result = -1;
        var w = NewDialog(owner, title);
        var list = new ListBox { Height = 180, Width = 380, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var i in items) list.Items.Add(i);
        if (items.Count > 0) list.SelectedIndex = items.Count - 1;
        var root = new DockPanel { Margin = new Thickness(14, 14, 14, 10) };
        var buttons = ButtonRow(new[] { okText, "Cancel" }, i => { if (i == 0) result = list.SelectedIndex; w.Close(); });
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
        stack.Children.Add(list);
        root.Children.Add(stack);
        list.MouseDoubleClick += (_, _) => { if (list.SelectedIndex >= 0) { result = list.SelectedIndex; w.Close(); } };
        w.Content = root;
        w.ShowDialog();
        return result;
    }

    private static XpWindow NewDialog(Window? owner, string title)
    {
        var w = new XpWindow
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner == null,
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            MinWidth = 280,
            Topmost = owner == null,
        };
        if (owner != null && owner.IsVisible) w.Owner = owner;
        return w;
    }

    private static StackPanel ButtonRow(string[] labels, Action<int> onClick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            var b = new Button { Content = labels[i], Margin = new Thickness(4, 0, 4, 0), IsDefault = i == 0, IsCancel = i == labels.Length - 1 && labels.Length > 1 };
            b.Click += (_, _) => onClick(idx);
            row.Children.Add(b);
        }
        return row;
    }

    private static FrameworkElement? IconVisual(XpIcon icon)
    {
        if (icon == XpIcon.None) return null;
        var (fill, glyph) = icon switch
        {
            XpIcon.Info => ((Brush)new SolidColorBrush(Color.FromRgb(0x0A, 0x5B, 0xD8)), "i"),
            XpIcon.Question => (new SolidColorBrush(Color.FromRgb(0x0A, 0x5B, 0xD8)), "?"),
            XpIcon.Warning => (new SolidColorBrush(Color.FromRgb(0xE8, 0xC2, 0x1A)), "!"),
            _ => (new SolidColorBrush(Color.FromRgb(0xC8, 0x35, 0x2B)), "×"),
        };
        var g = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        g.Children.Add(new Ellipse { Fill = fill, Stroke = Brushes.White, StrokeThickness = 1.5 });
        g.Children.Add(new TextBlock
        {
            Text = glyph, Foreground = icon == XpIcon.Warning ? Brushes.Black : Brushes.White,
            FontWeight = FontWeights.Bold, FontSize = 18, FontFamily = new FontFamily("Tahoma"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        return g;
    }
}

/// <summary>Small "please wait" window used while syncing before/after a game.</summary>
public sealed class XpProgress : XpWindow
{
    private readonly TextBlock _text;
    private readonly ProgressBar _bar;
    private bool _allowClose;

    public XpProgress(string title, string text)
    {
        Title = title;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        _text = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        _bar = new ProgressBar();
        _bar.SetResourceReference(StyleProperty, "XpBusyBarWide");
        var stack = new StackPanel { Margin = new Thickness(16) };
        stack.Children.Add(_text);
        stack.Children.Add(_bar);
        Content = stack;
        Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };
        Closed += (_, _) => _closed = true;
    }

    private bool _closed;

    public string Message { set => _text.Text = value; }

    /// <summary>Adds a Cancel button (and lets the X close the window) that calls <paramref name="onCancel"/>.</summary>
    public void AddCancel(Action onCancel)
    {
        var b = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsCancel = true };
        b.Click += (_, _) => onCancel();
        ((StackPanel)Content).Children.Add(b);
        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; onCancel(); } };
    }

    public void Done()
    {
        if (_closed) return;
        _allowClose = true;
        Close();
    }
}


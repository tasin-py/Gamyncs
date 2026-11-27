using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Gamyncs.Core;
using Microsoft.Win32;

namespace Gamyncs.Services;

public static class IconService
{
    /// <summary>Extracts the biggest icon from an exe and stores it as the game's PNG icon.</summary>
    public static bool ExtractToPng(string exePath, string pngPath)
    {
        foreach (var size in new[] { 256, 128, 64, 48, 32 })
        {
            var icons = new IntPtr[1];
            var ids = new uint[1];
            try
            {
                var n = Native.PrivateExtractIcons(exePath, 0, size, size, icons, ids, 1, 0);
                if (n == 0 || n == 0xFFFFFFFF || icons[0] == IntPtr.Zero) continue;
                var src = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                SavePng(src, pngPath);
                return true;
            }
            catch (Exception ex) { Log.Write($"Icon extract failed ({size}px): {ex.Message}"); }
            finally { if (icons[0] != IntPtr.Zero) Native.DestroyIcon(icons[0]); }
        }
        return false;
    }

    /// <summary>Copies a user-chosen image or another exe's icon as the game icon.</summary>
    public static bool SetCustom(string sourcePath, string pngPath)
    {
        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (ext is ".exe" or ".dll" or ".ico") return ExtractToPng(sourcePath, pngPath);
        try
        {
            var img = LoadBitmap(sourcePath);
            if (img == null) return false;
            SavePng(img, pngPath);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Writes the game's icon as a Windows .ico (shortcuts can't use a PNG) and returns its path,
    /// or null if the game has no icon. The file name carries a hash of the image, so Explorer's
    /// icon cache can't keep showing an older icon after the user changes it.
    /// </summary>
    public static string? IcoFor(string gameId)
    {
        var png = AppPaths.IconFile(gameId);
        if (!File.Exists(png)) return null;
        try
        {
            var bytes = File.ReadAllBytes(png);
            var name = "icon-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..10].ToLowerInvariant() + ".ico";
            var dir = AppPaths.GameDir(gameId);
            var ico = Path.Combine(dir, name);
            if (!File.Exists(ico))
            {
                var src = LoadBitmap(png);
                if (src == null) return null;
                WriteIco(src, ico);
            }
            foreach (var old in Directory.GetFiles(dir, "icon-*.ico"))
                if (!old.Equals(ico, StringComparison.OrdinalIgnoreCase)) try { File.Delete(old); } catch { }
            return ico;
        }
        catch (Exception ex) { Log.Write("Icon .ico: " + ex.Message); return null; }
    }

    /// <summary>An .ico with PNG frames at the sizes Explorer uses (16 to 256 px), image centered on a square.</summary>
    private static void WriteIco(BitmapSource src, string path)
    {
        var sizes = new[] { 16, 24, 32, 48, 64, 256 };
        var frames = new List<byte[]>();
        foreach (var s in sizes)
        {
            double scale = Math.Min((double)s / src.PixelWidth, (double)s / src.PixelHeight);
            double w = src.PixelWidth * scale, h = src.PixelHeight * scale;
            var dv = new System.Windows.Media.DrawingVisual();
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(dv, System.Windows.Media.BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
                dc.DrawImage(src, new Rect((s - w) / 2, (s - h) / 2, w, h));
            var rtb = new RenderTargetBitmap(s, s, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(dv);
            frames.Add(s >= 256 ? PngBytes(rtb) : DibBytes(rtb));
        }

        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)frames.Count); // ICONDIR
            int offset = 6 + 16 * frames.Count;
            for (int i = 0; i < frames.Count; i++)                                 // ICONDIRENTRY
            {
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(frames[i].Length); bw.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var f in frames) bw.Write(f);
        }
        File.Move(tmp, path, true);
    }

    private static byte[] PngBytes(BitmapSource src)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>A classic 32-bit icon frame (BITMAPINFOHEADER + bottom-up BGRA + empty AND mask), read by every Windows API.</summary>
    private static byte[] DibBytes(BitmapSource src)
    {
        int s = src.PixelWidth;
        var conv = new FormatConvertedBitmap(src, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var px = new byte[s * s * 4];
        conv.CopyPixels(px, s * 4, 0);
        int maskStride = ((s + 31) / 32) * 4;
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(s); bw.Write(s * 2);          // header size, width, height (XOR + AND)
        bw.Write((short)1); bw.Write((short)32); bw.Write(0); // planes, bpp, BI_RGB
        bw.Write(s * s * 4 + maskStride * s); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = s - 1; y >= 0; y--) bw.Write(px, y * s * 4, s * 4);
        bw.Write(new byte[maskStride * s]);
        bw.Flush();
        return ms.ToArray();
    }

    private static void SavePng(BitmapSource src, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    /// <summary>Loads an image without locking the file (so it can be replaced later).</summary>
    public static BitmapImage? LoadBitmap(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}

public static class ShortcutService
{
    public static string DesktopPath(GameEntry g) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Safe(g.Name) + ".lnk");

    public static string StartMenuPath(GameEntry g) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Gamyncs Games", Safe(g.Name) + ".lnk");

    public static void CreateDesktop(GameEntry g) => Create(g, DesktopPath(g));
    public static void CreateStartMenu(GameEntry g) => Create(g, StartMenuPath(g));

    public static void RemoveAll(GameEntry g)
    {
        foreach (var p in new[] { DesktopPath(g), StartMenuPath(g) })
            try { if (File.Exists(p)) File.Delete(p); } catch { }
    }

    /// <summary>Gamyncs' own desktop shortcut (used by the installer's "Add Gamyncs to Desktop").</summary>
    public static string AppDesktopPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Gamyncs.lnk");

    public static void CreateAppDesktop() =>
        CreateLink(AppDesktopPath, "", "Sync your game saves across PCs", AppPaths.ExePath + ",0");

    /// <summary>Creates a shortcut that opens the game through Gamyncs (sync first, then launch).</summary>
    private static void Create(GameEntry g, string lnkPath)
    {
        // The game's icon as shown in Gamyncs (custom or from its exe); else the exe; else Gamyncs.
        var icon = IconService.IcoFor(g.Id) is { } ico ? ico + ",0"
                 : g.IsLocated ? g.ExePath + ",0" : AppPaths.ExePath + ",0";
        CreateLink(lnkPath, $"--launch {g.Id}", $"Play {g.Name} (saves synced by Gamyncs)", icon);
        Native.SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Re-creates the game's existing shortcuts, e.g. after its icon changed.</summary>
    public static void Refresh(GameEntry g)
    {
        try
        {
            if (File.Exists(DesktopPath(g))) CreateDesktop(g);
            if (File.Exists(StartMenuPath(g))) CreateStartMenu(g);
        }
        catch (Exception ex) { Log.Write("Shortcut refresh: " + ex.Message); }
    }

    private static void CreateLink(string lnkPath, string args, string description, string icon)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic lnk = shell.CreateShortcut(lnkPath);
            lnk.TargetPath = AppPaths.ExePath;
            lnk.Arguments = args;
            lnk.WorkingDirectory = Path.GetDirectoryName(AppPaths.ExePath);
            lnk.Description = description;
            lnk.IconLocation = icon;
            lnk.Save();
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk);
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }

    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "Game" : name.Trim();
    }
}

public static class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue("Gamyncs") is string;
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue("Gamyncs", $"\"{AppPaths.ExePath}\" --tray");
        else k.DeleteValue("Gamyncs", false);
    }
}

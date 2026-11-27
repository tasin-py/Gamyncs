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
    private static void Create(GameEntry g, string lnkPath) =>
        CreateLink(lnkPath, $"--launch {g.Id}", $"Play {g.Name} (saves synced by Gamyncs)",
            g.IsLocated ? g.ExePath + ",0" : AppPaths.ExePath + ",0");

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

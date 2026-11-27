using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Gamyncs.Core;

namespace Gamyncs.Services;

/// <summary>Zips, hashes and safely restores a game's save folder.</summary>
public static class SaveArchiver
{
    /// <summary>Content fingerprint of a folder: relative paths + file contents. Timestamps are ignored.</summary>
    public static string HashFolder(string dir)
    {
        if (!Directory.Exists(dir)) return "";
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Rel: Path.GetRelativePath(dir, f).Replace('\\', '/')))
            .OrderBy(f => f.Rel, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return "";
        var buffer = new byte[81920];
        foreach (var f in files)
        {
            sha.AppendData(Encoding.UTF8.GetBytes(f.Rel.ToLowerInvariant() + "\n"));
            using var s = new FileStream(f.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920);
            int n;
            while ((n = s.Read(buffer, 0, buffer.Length)) > 0) sha.AppendData(buffer, 0, n);
        }
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    public static (long Size, int Count) Measure(string dir)
    {
        if (!Directory.Exists(dir)) return (0, 0);
        long size = 0; int count = 0;
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            size += new FileInfo(f).Length; count++;
        }
        return (size, count);
    }

    /// <summary>When the game last wrote any file in the folder (now if it can't be read).</summary>
    public static DateTime LatestWriteUtc(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.UtcNow).Max();
        }
        catch { return DateTime.UtcNow; }
    }

    /// <summary>Zips the save folder into <paramref name="zipPath"/>.</summary>
    public static void Zip(string dir, string zipPath)
    {
        var tmp = zipPath + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
                var entry = zip.CreateEntry(rel, CompressionLevel.Optimal);
                entry.LastWriteTime = File.GetLastWriteTime(f);
                using var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var dst = entry.Open();
                src.CopyTo(dst);
            }
        }
        File.Move(tmp, zipPath, true);
    }

    /// <summary>
    /// Replaces the save folder with the zip's contents.
    /// Extracts to a temp folder first, checks it, then swaps folders; on any failure the old folder is put back.
    /// </summary>
    public static void RestoreZip(string zipPath, string saveDir, string? expectedHash)
    {
        var parent = Path.GetDirectoryName(saveDir.TrimEnd('\\'))!;
        Directory.CreateDirectory(parent);
        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        var staging = saveDir.TrimEnd('\\') + ".gamyncs-new-" + stamp;
        var old = saveDir.TrimEnd('\\') + ".gamyncs-old-" + stamp;

        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        ZipFile.ExtractToDirectory(zipPath, staging);

        if (!string.IsNullOrEmpty(expectedHash))
        {
            var got = HashFolder(staging);
            if (got != expectedHash)
            {
                Directory.Delete(staging, true);
                throw new InvalidDataException("The downloaded save is damaged (fingerprint mismatch). Nothing was changed.");
            }
        }

        bool hadOld = Directory.Exists(saveDir);
        try
        {
            if (hadOld) Directory.Move(saveDir, old);
            Directory.Move(staging, saveDir);
        }
        catch
        {
            // roll back
            if (!Directory.Exists(saveDir) && hadOld && Directory.Exists(old)) Directory.Move(old, saveDir);
            if (Directory.Exists(staging)) TryDelete(staging);
            throw;
        }
        if (hadOld) TryDelete(old);
    }

    private static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, true); } catch (Exception ex) { Log.Write($"Could not delete {dir}: {ex.Message}"); }
    }
}

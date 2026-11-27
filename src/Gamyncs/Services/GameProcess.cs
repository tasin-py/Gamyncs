using System.Diagnostics;
using Gamyncs.Core;

namespace Gamyncs.Services;

/// <summary>Starts a game and waits until it (and anything it spawned from its folder) has closed.</summary>
public static class GameProcess
{
    private static string GameFolder(GameEntry g) => Path.GetDirectoryName(g.ExePath)!.TrimEnd('\\') + "\\";

    /// <summary>True if any process is running from the game's install folder.</summary>
    public static bool IsRunning(GameEntry game) => FindRunning(game).Count > 0;

    /// <summary>Processes running from the game's install folder.</summary>
    private static List<Process> FindRunning(GameEntry game)
    {
        var found = new List<Process>();
        if (!game.IsLocated) return found;
        var folder = GameFolder(game);
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            bool keep = false;
            try
            {
                if (p.Id != self && p.Id > 4)
                {
                    var path = Native.GetProcessPath(p.Id);
                    keep = path != null && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            if (keep) found.Add(p); else p.Dispose();
        }
        return found;
    }

    public static Process Start(GameEntry game)
    {
        var psi = new ProcessStartInfo(game.ExePath)
        {
            Arguments = game.Arguments,
            WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
            UseShellExecute = true,
        };
        return Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the game.");
    }

    /// <summary>
    /// Waits for the game to finish without polling while it runs: we wait on the game's process handles,
    /// which costs no CPU. Many games start through a small launcher exe that quits immediately, so after
    /// a process exits we briefly look for the real game process in the game folder.
    /// </summary>
    public static async Task WaitForGameToCloseAsync(GameEntry game, Process started, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try { await started.WaitForExitAsync(ct); } catch (InvalidOperationException) { }
        started.Dispose();

        // Launcher stubs hand over within seconds: allow up to 2 minutes for the real game to appear.
        // Anything that ran longer was the game itself, so only check briefly for a restart.
        var grace = sw.Elapsed < TimeSpan.FromSeconds(20) ? TimeSpan.FromSeconds(120) : TimeSpan.FromSeconds(8);

        while (!ct.IsCancellationRequested)
        {
            var until = DateTime.UtcNow + grace;
            List<Process> running;
            while ((running = FindRunning(game)).Count == 0)
            {
                if (DateTime.UtcNow > until) return;
                await Task.Delay(4000, ct);
            }

            Native.TrimMemory();
            // Block on the handles: zero CPU until the game closes.
            foreach (var p in running)
            {
                try { await p.WaitForExitAsync(ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception)
                {
                    // e.g. an elevated game we can't wait on directly: check every 5 s instead
                    while (!ct.IsCancellationRequested && Native.GetProcessPath(p.Id) != null)
                        await Task.Delay(5000, ct);
                }
                finally { p.Dispose(); }
            }
            // The game may restart itself or hand over to another exe; check a few more seconds.
            grace = TimeSpan.FromSeconds(8);
        }
    }
}

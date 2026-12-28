using System.ComponentModel;
using System.Diagnostics;
using Gym.Updates;

namespace Gym.Updater;

/// <summary>Our apps on this PC: found by the exact path of their exe, opened again in the session of their user.</summary>
internal static class RunningApps
{
    public sealed record Found(string Exe, int ProcessId, int Session, DateTimeOffset StartedAt);

    public static List<Found> Find(string appFolder, IEnumerable<string> exes)
    {
        var found = new List<Found>();
        foreach (var exe in exes)
        {
            var path = Path.Combine(appFolder, exe);
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            {
                using (process)
                {
                    try
                    {
                        if (string.Equals(process.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                        {
                            found.Add(new Found(exe, process.Id, process.SessionId, process.StartTime));
                        }
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                    {
                        // It ended just now.
                    }
                }
            }
        }

        return found;
    }

    /// <summary>Adds the apps that run now to the list; true when there was a new one.</summary>
    public static bool Remember(string appFolder, IEnumerable<string> exes, List<RunningApp> apps)
    {
        var added = false;
        foreach (var found in Find(appFolder, exes))
        {
            var app = new RunningApp { Exe = found.Exe, Arguments = Native.ArgumentsOf(found.ProcessId), Session = found.Session };
            if (!apps.Contains(app))
            {
                apps.Add(app);
                added = true;
            }
        }

        return added;
    }

    public static void Open(string appFolder, IEnumerable<RunningApp> apps, IReadOnlyCollection<string> allowed, Action<string> log)
    {
        foreach (var app in apps)
        {
            var path = Path.Combine(appFolder, app.Exe);
            if (!allowed.Contains(app.Exe) || !File.Exists(path))
            {
                continue;
            }

            var already = new List<RunningApp>();
            Remember(appFolder, [app.Exe], already);
            if (already.Contains(app))
            {
                continue;
            }

            try
            {
                Native.StartInSession(app.Session, path, app.Arguments);
                log($"Opened {app.Exe} {app.Arguments} again (session {app.Session}).");
            }
            catch (Win32Exception ex)
            {
                // The user signed out meanwhile: the app starts when they open it.
                log($"{app.Exe} was not opened in session {app.Session}: {ex.Message}");
            }
        }
    }
}

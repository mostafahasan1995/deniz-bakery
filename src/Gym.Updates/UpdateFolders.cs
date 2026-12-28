using System.Security.AccessControl;
using System.Security.Principal;

namespace Gym.Updates;

/// <summary>
/// The updater's files, under the program folder in Program Files: only SYSTEM and administrators can write there, so
/// nobody else can swap a setup between its check and its run, or plant a job for the SYSTEM task.
/// </summary>
public sealed class UpdateFolders(string appFolder, SetupRole role)
{
    public string App { get; } = Path.GetFullPath(appFolder);

    public SetupRole Role { get; } = role;

    public string Root => Path.Combine(App, "Updates", Role == SetupRole.Server ? "server" : "station");

    /// <summary>Downloaded releases, one folder per version.</summary>
    public string Packages => Path.Combine(Root, "packages");

    public string Package(ReleaseVersion version) => Path.Combine(Packages, version.ToString());

    /// <summary>The setup of the installed version: every setup stores a copy of itself here.</summary>
    public string InstalledSetup => Path.Combine(Root, "installed", "setup.exe");

    /// <summary>Its copy while an update runs: what a failed update goes back to.</summary>
    public string PreviousSetup => Path.Combine(Root, "rollback", "setup.exe");

    /// <summary>The updater runs from a copy here, so the setup can replace the installed one.</summary>
    public string RunFolder => Path.Combine(Root, "run");

    public string RunningUpdater => Path.Combine(RunFolder, "Gym.Updater.exe");

    public string InstalledUpdater => Path.Combine(App, "Updater", "Gym.Updater.exe");

    /// <summary>TEMP of the setups the updater starts.</summary>
    public string Temp => Path.Combine(Root, "run", "temp");

    public string Logs => Path.Combine(Root, "logs");

    /// <summary>The update in progress; what a restart after a power cut goes on with.</summary>
    public string Job => Path.Combine(Root, "job.json");

    /// <summary>How the last update ended.</summary>
    public string Result => Path.Combine(Root, "result.json");

    /// <summary>The last look for a new release (server).</summary>
    public string Check => Path.Combine(Root, "check.json");

    /// <summary>What the apps on this PC show (station): an update waits, or runs.</summary>
    public string Status => Path.Combine(Root, "status.json");

    /// <summary>While this file exists the server answers only /health: no work can arrive that a rollback would lose.</summary>
    public string Hold => Path.Combine(Root, "hold");

    public void Create()
    {
        Directory.CreateDirectory(Packages);
        Directory.CreateDirectory(RunFolder);
        Directory.CreateDirectory(Logs);
    }

    /// <summary>
    /// Throws when anybody but SYSTEM, administrators or Windows' own installer may write in the folder (a changed
    /// Program Files). Checked again by the process that runs the setup.
    /// </summary>
    public void RequireAdminOnly()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        foreach (var folder in new[] { App, Path.Combine(App, "Updates"), Root, Packages, RunFolder })
        {
            var info = new DirectoryInfo(folder);
            if (!info.Exists)
            {
                continue;
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || OthersCanWrite(info))
            {
                throw new UpdateException(UpdateErrors.UnsafeFolder, $"Not only administrators can write in {folder}.");
            }
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool OthersCanWrite(DirectoryInfo folder)
    {
        const FileSystemRights write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete
            | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        const int genericWrite = 0x40000000, genericAll = 0x10000000;
        foreach (FileSystemAccessRule rule in folder.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            var sid = rule.IdentityReference.Value;
            var trusted = sid is "S-1-5-18" or "S-1-5-32-544" or "S-1-3-0"
                or "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
            if (!trusted && rule.AccessControlType == AccessControlType.Allow
                && ((rule.FileSystemRights & write) != 0 || ((int)rule.FileSystemRights & (genericWrite | genericAll)) != 0))
            {
                return true;
            }
        }

        return false;
    }
}

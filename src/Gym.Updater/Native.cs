using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Gym.Updater;

internal static unsafe partial class Native
{
    /// <summary>The command line of a process without the program itself; empty when it cannot be read.</summary>
    public static string ArgumentsOf(int processId)
    {
        const uint queryLimitedInformation = 0x1000;
        const int commandLineInformation = 60;
        var process = OpenProcess(queryLimitedInformation, false, (uint)processId);
        if (process == 0)
        {
            return "";
        }

        try
        {
            _ = NtQueryInformationProcess(process, commandLineInformation, null, 0, out var size);
            if (size is < 16 or > 0x20000)
            {
                return "";
            }

            var buffer = new byte[size];
            fixed (byte* start = buffer)
            {
                if (NtQueryInformationProcess(process, commandLineInformation, start, size, out _) != 0)
                {
                    return "";
                }

                // UNICODE_STRING: length in bytes, maximum length, pointer into this buffer.
                var length = *(ushort*)start;
                var text = *(char**)(start + 8);
                return text is null ? "" : WithoutProgram(new string(text, 0, length / 2));
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    internal static string WithoutProgram(string commandLine)
    {
        var line = commandLine.TrimStart();
        var end = line.StartsWith('"') ? line.IndexOf('"', 1) : line.IndexOf(' ') - 1;
        return end < 0 ? "" : line[(end + 1)..].Trim();
    }

    /// <summary>Starts a program as the user signed in to a session, with their normal rights and environment.</summary>
    public static void StartInSession(int session, string path, string arguments)
    {
        const uint unicodeEnvironment = 0x400, newProcessGroup = 0x200;
        if (!WTSQueryUserToken((uint)session, out var token))
        {
            throw new Win32Exception();
        }

        nint environment = 0;
        try
        {
            if (!CreateEnvironmentBlock(out environment, token, false))
            {
                throw new Win32Exception();
            }

            var commandLine = $"\"{path}\" {arguments}".TrimEnd() + '\0';
            var line = commandLine.ToCharArray(); // Windows may write into it
            var startup = new StartupInfo { Size = (uint)sizeof(StartupInfo) };
            fixed (char* desktop = "winsta0\\default", linePointer = line)
            {
                startup.Desktop = desktop;
                if (!CreateProcessAsUser(
                        token, path, linePointer, 0, 0, false, unicodeEnvironment | newProcessGroup, environment,
                        Path.GetDirectoryName(path)!, &startup, out var process))
                {
                    throw new Win32Exception();
                }

                CloseHandle(process.Thread);
                CloseHandle(process.Process);
            }
        }
        finally
        {
            if (environment != 0)
            {
                DestroyEnvironmentBlock(environment);
            }

            CloseHandle(token);
        }
    }

    /// <summary>
    /// A Windows job around a setup: everything it started ends with it, so a setup that was killed or timed out leaves no
    /// script behind that works against the rollback.
    /// </summary>
    public sealed class ProcessGroup : IDisposable
    {
        private readonly nint handle;

        public ProcessGroup()
        {
            const int extendedLimitInformation = 9;
            const uint killOnJobClose = 0x2000;
            handle = CreateJobObject(0, null);
            var limits = new ExtendedLimits { LimitFlags = killOnJobClose };
            if (handle == 0 || !SetInformationJobObject(handle, extendedLimitInformation, &limits, (uint)sizeof(ExtendedLimits)))
            {
                throw new Win32Exception();
            }
        }

        public void Add(Process process)
        {
            if (!AssignProcessToJobObject(handle, process.Handle))
            {
                throw new Win32Exception();
            }
        }

        public void Dispose()
        {
            TerminateJobObject(handle, 1);
            CloseHandle(handle);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public char* Reserved;
        public char* Desktop;
        public char* Title;
        public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public ushort ShowWindow, Reserved2Size;
        public byte* Reserved2;
        public nint Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process, Thread;
        public uint ProcessId, ThreadId;
    }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION (64-bit).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryInformationProcess(nint process, int informationClass, byte* information, uint size, out uint needed);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQueryUserToken(uint session, out nint token);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateEnvironmentBlock(out nint environment, nint token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyEnvironmentBlock(nint environment);

    [LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessAsUser(
        nint token, string application, char* commandLine, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string folder,
        StartupInfo* startup, out ProcessInformation process);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateJobObject(nint attributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int informationClass, ExtendedLimits* information, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(nint job, uint exitCode);
}

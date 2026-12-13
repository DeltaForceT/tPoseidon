using System.Diagnostics;
using System.Runtime.InteropServices;

namespace tPoseidon.Hosting.Processes;

public readonly record struct MemoryUse(long WorkingSet, long Private);

public static class ProcessMemory
{
    public static MemoryUse Of(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (OperatingSystem.IsWindows())
        {
            var counters = new Counters { Size = (uint)Marshal.SizeOf<Counters>() };
            if (GetProcessMemoryInfo(process.SafeHandle.DangerousGetHandle(), ref counters, counters.Size))
            {
                return new MemoryUse((long)counters.WorkingSet, (long)counters.Private);
            }
        }

        return new MemoryUse(process.WorkingSet64, process.PrivateMemorySize64);
    }

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref Counters counters, uint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Counters
    {
        public uint Size;
        public uint PageFaults;
        public nuint PeakWorkingSet;
        public nuint WorkingSet;
        public nuint PeakPagedPool;
        public nuint PagedPool;
        public nuint PeakNonPagedPool;
        public nuint NonPagedPool;
        public nuint PageFile;
        public nuint PeakPageFile;
        public nuint Private;
    }
}

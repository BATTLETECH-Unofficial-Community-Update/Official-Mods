using System;
using System.Runtime.InteropServices;

namespace FastPathing
{
    internal static class WorkerCount
    {
        // RelationProcessorCore returns one variable-sized record per physical core.
        private const int RelationProcessorCore = 0;
        private const int ErrorInsufficientBuffer = 122;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformationEx(
            int relationship, IntPtr buffer, ref int size);

        internal static int Resolve(int setting)
        {
            if (setting != -1) return Math.Max(0, Math.Min(16, setting));
            int cores = PhysicalCores();
            if (cores == 0)
            {
                Log.Info("CPU topology unavailable; automatic pathing workers disabled");
                return 0;
            }
            int count = Math.Min(4, Math.Max(0, Math.Min(cores, Environment.ProcessorCount) - 1));
            Log.Info($"automatic worker count: {cores} physical cores, {Environment.ProcessorCount} logical processors available, {count} pathing workers");
            return count;
        }

        private static int PhysicalCores()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return 0;
            int size = 0;
            GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref size);
            if (Marshal.GetLastWin32Error() != ErrorInsufficientBuffer || size <= 0) return 0;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buffer, ref size)) return 0;
                int cores = 0;
                for (int offset = 0; offset < size;)
                {
                    const int headerSize = 8;
                    if (size - offset < headerSize) return 0;
                    int length = Marshal.ReadInt32(buffer, offset + 4);
                    if (length < headerSize || length > size - offset) return 0;
                    cores++;
                    offset += length;
                }
                return cores;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}

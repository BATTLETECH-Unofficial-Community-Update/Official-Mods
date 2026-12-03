using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FastPathing
{
    internal sealed class NativeBlockerSlots : SafeHandle
    {
        private const uint CommitAndReserve = 0x3000;
        private const uint ReadWrite = 0x04;
        private const uint Release = 0x8000;
        private static int _liveRegions;

        public static int LiveRegions => Volatile.Read(ref _liveRegions);
        public override bool IsInvalid => handle == IntPtr.Zero;

        private NativeBlockerSlots(IntPtr address) : base(IntPtr.Zero, ownsHandle: true)
        {
            SetHandle(address);
            Interlocked.Increment(ref _liveRegions);
        }

        internal static NativeBlockerSlots Allocate(int bytes)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;

            var address = VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)bytes, CommitAndReserve, ReadWrite);
            if (address != IntPtr.Zero) return new NativeBlockerSlots(address);

            Log.Info($"VirtualAlloc failed for the blocker cache (Win32 error {Marshal.GetLastWin32Error()}); using managed storage");
            return null;
        }

        // A lookup or store can still be running when a height change retires its table.
        internal bool TryAcquire()
        {
            bool acquired = false;
            try { DangerousAddRef(ref acquired); }
            catch (ObjectDisposedException) { }
            return acquired;
        }

        protected override bool ReleaseHandle()
        {
            if (!VirtualFree(handle, UIntPtr.Zero, Release)) return false;
            Interlocked.Decrement(ref _liveRegions);
            return true;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);
    }
}

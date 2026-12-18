using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ultima.Windows
{
    public partial class ClientProcessHandle : CriticalHandleZeroOrMinusOneIsInvalid
    {
        public static ClientProcessHandle Invalid = new ClientProcessHandle(new IntPtr(-1));

        public ClientProcessHandle()
        { }

        public ClientProcessHandle(IntPtr value)
        {
            handle = value;
        }

        internal IntPtr RawHandle => handle;

        protected override bool ReleaseHandle()
        {
            return CloseHandle(handle) == 0;
        }

        [LibraryImport("Kernel32")]
        private static partial int CloseHandle(IntPtr handle);
    }
}

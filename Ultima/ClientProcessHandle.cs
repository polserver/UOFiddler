using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ultima
{
    public class ClientProcessHandle : CriticalHandleZeroOrMinusOneIsInvalid
    {
        public static ClientProcessHandle Invalid = new ClientProcessHandle(new IntPtr(-1));

        public ClientProcessHandle()
        { }

        public ClientProcessHandle(IntPtr value)
        {
            handle = value;
        }

        protected override bool ReleaseHandle()
        {
            return CloseHandle(this) == 0;
        }

        [DllImport("Kernel32")]
        private static extern int CloseHandle(ClientProcessHandle handle);
    }
}

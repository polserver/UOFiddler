using System;
using Microsoft.Win32.SafeHandles;

namespace Ultima.Windows
{
    public class ClientWindowHandle : CriticalHandleZeroOrMinusOneIsInvalid
    {
        public static ClientWindowHandle Invalid = new ClientWindowHandle(new IntPtr(-1));

        public ClientWindowHandle()
        { }

        public ClientWindowHandle(IntPtr value)
        {
            handle = value;
        }

        internal IntPtr RawHandle => handle;

        protected override bool ReleaseHandle()
        {
            if (!IsClosed)
            {
                return ReleaseHandle();
            }

            return true;
        }
    }
}

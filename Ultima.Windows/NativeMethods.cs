using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ultima.Windows
{
    public static partial class NativeMethods
    {
        public static int IsWindow(ClientWindowHandle window)
        {
            return Interop.IsWindow(window.RawHandle);
        }

        public static int GetWindowThreadProcessId(ClientWindowHandle window, out int processId)
        {
            return Interop.GetWindowThreadProcessId(window.RawHandle, out processId);
        }

        public static int _lread(SafeFileHandle hFile, Span<byte> lpBuffer, int wBytes)
        {
            return Interop._lread(hFile, lpBuffer, wBytes);
        }

        public static ClientProcessHandle OpenProcess(
            int desiredAccess, int inheritClientHandle, int processId)
        {
            return new ClientProcessHandle(Interop.OpenProcess(desiredAccess, inheritClientHandle, processId));
        }

        public static int ReadProcessMemory(
            ClientProcessHandle process, nint baseAddress, Span<byte> buffer, int size, ref int op)
        {
            int result = Interop.ReadProcessMemory(process.RawHandle, baseAddress, buffer, size, out nint bytesRead);
            op = (int)bytesRead;

            return result;
        }

        public static int WriteProcessMemory(
            ClientProcessHandle process, nint baseAddress, ReadOnlySpan<byte> buffer, int size, int nullMe)
        {
            return Interop.WriteProcessMemory(process.RawHandle, baseAddress, buffer, size, nullMe);
        }

        public static int SetForegroundWindow(ClientWindowHandle hWnd)
        {
            return Interop.SetForegroundWindow(hWnd.RawHandle);
        }

        public static bool ShowWindow(ClientWindowHandle handle, int nCmdShow)
        {
            return Interop.ShowWindow(handle.RawHandle, nCmdShow);
        }

        public static nint SendMessage(ClientWindowHandle hWnd, int wMsg, nint wParam, nint lParam)
        {
            return Interop.SendMessage(hWnd.RawHandle, wMsg, wParam, lParam);
        }

        public static bool PostMessage(ClientWindowHandle hWnd, int wMsg, nint wParam, nint lParam)
        {
            return Interop.PostMessage(hWnd.RawHandle, wMsg, wParam, lParam);
        }

        public static int OemKeyScan(int wOemChar)
        {
            return Interop.OemKeyScan(wOemChar);
        }

        public static ClientWindowHandle FindWindow(string lpClassName, string lpWindowName)
        {
            return new ClientWindowHandle(Interop.FindWindow(lpClassName, lpWindowName));
        }

        public static int GetWindowText(IntPtr hWnd, Span<char> text)
        {
            return Interop.GetWindowText(hWnd, text, text.Length);
        }

        public static int GetWindowTextLength(IntPtr hWnd)
        {
            return Interop.GetWindowTextLength(hWnd);
        }

        public static bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam)
        {
            IntPtr callback = Marshal.GetFunctionPointerForDelegate(enumProc);
            bool result = Interop.EnumWindows(callback, lParam);
            GC.KeepAlive(enumProc);

            return result;
        }

        // Delegate to filter which windows to include
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private static partial class Interop
        {
            [LibraryImport("User32")]
            public static partial int IsWindow(IntPtr window);

            [LibraryImport("User32")]
            public static partial int GetWindowThreadProcessId(IntPtr window, out int processId);

            [LibraryImport("Kernel32")]
            public static partial int _lread(SafeFileHandle hFile, Span<byte> lpBuffer, int wBytes);

            [LibraryImport("Kernel32")]
            public static partial IntPtr OpenProcess(int desiredAccess, int inheritClientHandle, int processId);

            [LibraryImport("Kernel32")]
            public static partial int ReadProcessMemory(
                IntPtr process, nint baseAddress, Span<byte> buffer, nint size, out nint bytesRead);

            [LibraryImport("Kernel32")]
            public static partial int WriteProcessMemory(
                IntPtr process, nint baseAddress, ReadOnlySpan<byte> buffer, nint size, nint bytesWritten);

            [LibraryImport("User32")]
            public static partial int SetForegroundWindow(IntPtr hWnd);

            [LibraryImport("User32")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static partial bool ShowWindow(IntPtr handle, int nCmdShow);

            [LibraryImport("User32", EntryPoint = "SendMessageW")]
            public static partial nint SendMessage(IntPtr hWnd, int wMsg, nint wParam, nint lParam);

            [LibraryImport("User32", EntryPoint = "PostMessageW")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static partial bool PostMessage(IntPtr hWnd, int wMsg, nint wParam, nint lParam);

            [LibraryImport("User32")]
            public static partial int OemKeyScan(int wOemChar);

            [LibraryImport("user32", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
            public static partial IntPtr FindWindow(string lpClassName, string lpWindowName);

            [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
            public static partial int GetWindowText(IntPtr hWnd, Span<char> strText, int maxCount);

            [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
            public static partial int GetWindowTextLength(IntPtr hWnd);

            [LibraryImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static partial bool EnumWindows(IntPtr enumProc, IntPtr lParam);
        }
    }
}

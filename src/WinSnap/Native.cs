using System;
using System.Runtime.InteropServices;

namespace WinSnap
{
    /// <summary>A window rectangle (left, top, right, bottom), physical pixels. Same layout as Win32 RECT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WsRect : IEquatable<WsRect>
    {
        public int Left, Top, Right, Bottom;

        public WsRect(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }

        public int Width => Right - Left;
        public int Height => Bottom - Top;

        public bool Equals(WsRect o) => Left == o.Left && Top == o.Top && Right == o.Right && Bottom == o.Bottom;
        public override bool Equals(object obj) => obj is WsRect r && Equals(r);
        public override int GetHashCode() => Left ^ (Top << 8) ^ (Right << 16) ^ (Bottom << 24);
        public static bool operator ==(WsRect a, WsRect b) => a.Equals(b);
        public static bool operator !=(WsRect a, WsRect b) => !a.Equals(b);
        public override string ToString() => "{" + Left + "," + Top + "," + Right + "," + Bottom + "}";
    }

    // Only blittable signatures: the same declarations work on .NET Framework and under NativeAOT.
    internal static unsafe class Native
    {
        internal const uint CLSCTX_LOCAL_SERVER = 0x4;
        internal const int SW_SHOWNOACTIVATE = 4;
        internal const uint GW_HWNDPREV = 3;
        internal const int GWL_EXSTYLE = -20;
        internal const long WS_EX_TOOLWINDOW = 0x80;
        internal const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        internal const uint MONITOR_DEFAULTTONEAREST = 2;
        internal const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        internal const int APTTYPE_STA = 0, APTTYPE_MAINSTA = 3;
        internal const int DPI_AWARENESS_PER_MONITOR_AWARE = 2;
        internal const uint GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS = 0x4, GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT = 0x2;
        internal const uint LOAD_LIBRARY_AS_DATAFILE = 0x2;
        internal static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));
        internal static readonly IntPtr HKEY_CLASSES_ROOT = new IntPtr(unchecked((int)0x80000000));
        internal const uint REG_SZ = 1, RRF_RT_REG_SZ = 0x2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct WINDOWPLACEMENT { public uint length, flags, showCmd; public POINT ptMinPosition, ptMaxPosition; public WsRect rcNormalPosition; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MONITORINFO { public uint cbSize; public WsRect rcMonitor, rcWork; public uint dwFlags; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct MONITORINFOEXW { public uint cbSize; public WsRect rcMonitor, rcWork; public uint dwFlags; public fixed char szDevice[32]; }

        internal const int ENUM_CURRENT_SETTINGS = -1;
        internal const int DEVMODEW_SIZE = 220, DEVMODEW_PELSWIDTH = 172, DEVMODEW_PELSHEIGHT = 176;

        [DllImport("user32.dll")] internal static extern int IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern int IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern int ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll", SetLastError = true)] internal static extern int GetWindowRect(IntPtr hwnd, WsRect* rect);
        [DllImport("user32.dll", SetLastError = true)] internal static extern int SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] internal static extern int GetWindowPlacement(IntPtr hwnd, WINDOWPLACEMENT* wp);
        [DllImport("user32.dll", SetLastError = true)] internal static extern int SetWindowPlacement(IntPtr hwnd, WINDOWPLACEMENT* wp);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLong64(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern int GetMonitorInfoW(IntPtr monitor, MONITORINFO* info);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attr, void* value, uint size);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] internal static extern int GetMonitorInfoExW(IntPtr monitor, MONITORINFOEXW* info);
        [DllImport("user32.dll")] internal static extern int EnumDisplaySettingsW(char* device, int mode, byte* devmode);
        [DllImport("ole32.dll")] internal static extern int CoCreateInstance(Guid* clsid, IntPtr outer, uint ctx, Guid* iid, IntPtr* result);
        [DllImport("ole32.dll")] internal static extern int CoGetApartmentType(int* kind, int* qualifier);
        [DllImport("kernel32.dll")] internal static extern int GetModuleHandleExW(uint flags, IntPtr address, IntPtr* module);
        [DllImport("kernel32.dll")] internal static extern uint GetModuleFileNameW(IntPtr module, char* buf, uint len);
        [DllImport("kernel32.dll")] internal static extern IntPtr GetModuleHandleW(char* name);
        [DllImport("kernel32.dll")] internal static extern IntPtr GetProcAddress(IntPtr module, byte* name);
        [DllImport("kernel32.dll")] internal static extern IntPtr LoadLibraryExW(char* path, IntPtr file, uint flags);
        [DllImport("kernel32.dll")] internal static extern int FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll")] internal static extern IntPtr FindResourceW(IntPtr module, IntPtr name, char* type);
        [DllImport("advapi32.dll")] internal static extern int RegGetValueW(IntPtr key, char* sub, char* value, uint flags, uint* kind, void* data, uint* len);
        [DllImport("advapi32.dll")] internal static extern int RegSetKeyValueW(IntPtr key, char* sub, char* value, uint kind, void* data, uint len);
        [DllImport("advapi32.dll")] internal static extern int RegDeleteTreeW(IntPtr key, char* sub);

        internal static long GetExStyle(IntPtr hwnd) =>
            IntPtr.Size == 8 ? (long)GetWindowLong64(hwnd, GWL_EXSTYLE) : GetWindowLong32(hwnd, GWL_EXSTYLE);

        /// <summary>A user32 export looked up by name (newer Windows only), or zero.</summary>
        internal static IntPtr User32Proc(string name)
        {
            IntPtr user32;
            fixed (char* n = "user32.dll") user32 = GetModuleHandleW(n);
            if (user32 == IntPtr.Zero) return IntPtr.Zero;
            byte[] ascii = new byte[name.Length + 1];
            for (int i = 0; i < name.Length; i++) ascii[i] = (byte)name[i];
            fixed (byte* p = ascii) return GetProcAddress(user32, p);
        }

        private static IntPtr _isWindowArranged = (IntPtr)(-1);

        /// <summary>IsWindowArranged (Windows 10 2004+/Windows 11); null where user32 lacks it.</summary>
        internal static bool? IsWindowArranged(IntPtr hwnd)
        {
            if (_isWindowArranged == (IntPtr)(-1)) _isWindowArranged = User32Proc("IsWindowArranged");
            if (_isWindowArranged == IntPtr.Zero) return null;
            return ((delegate* unmanaged[Stdcall]<IntPtr, int>)_isWindowArranged)(hwnd) != 0;
        }

        /// <summary>The calling thread's DPI_AWARENESS; null before Windows 10 1607.</summary>
        internal static int? ThreadDpiAwareness()
        {
            IntPtr get = User32Proc("GetThreadDpiAwarenessContext"), aw = User32Proc("GetAwarenessFromDpiAwarenessContext");
            if (get == IntPtr.Zero || aw == IntPtr.Zero) return null;
            IntPtr ctx = ((delegate* unmanaged[Stdcall]<IntPtr>)get)();
            return ((delegate* unmanaged[Stdcall]<IntPtr, int>)aw)(ctx);
        }

        /// <summary>
        /// Whether this thread's coordinates on the window's monitor are physical pixels: the monitor's
        /// rectangle as this thread sees it has the size of the monitor's real display mode. (DPI values
        /// are virtualized for a thread that is not DPI aware, so they cannot tell.) Null = unknown.
        /// </summary>
        internal static bool? MonitorCoordinatesArePhysical(IntPtr hwnd)
        {
            IntPtr m = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
            if (m == IntPtr.Zero || GetMonitorInfoExW(m, &mi) == 0) return null;
            byte* dm = stackalloc byte[DEVMODEW_SIZE];
            for (int i = 0; i < DEVMODEW_SIZE; i++) dm[i] = 0;
            *(ushort*)(dm + 68) = DEVMODEW_SIZE; // dmSize
            if (EnumDisplaySettingsW(mi.szDevice, ENUM_CURRENT_SETTINGS, dm) == 0) return null;
            int width = *(int*)(dm + DEVMODEW_PELSWIDTH), height = *(int*)(dm + DEVMODEW_PELSHEIGHT);
            int w = mi.rcMonitor.Width, h = mi.rcMonitor.Height;
            // A rotated monitor reports its mode in either order.
            return (w == width && h == height) || (w == height && h == width);
        }

        /// <summary>Function pointer <paramref name="slot"/> of a COM object's vtable.</summary>
        internal static IntPtr Slot(IntPtr obj, int slot) => (*(IntPtr**)obj)[slot];

        internal static void Release(IntPtr obj)
        {
            if (obj != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(obj, 2))(obj);
        }

        /// <summary>The HRESULT of the last failed SetLastError = true call on this thread.</summary>
        internal static int LastWin32HResult() => HResultFromWin32(Marshal.GetLastWin32Error());

        internal static int HResultFromWin32(int code) => code <= 0 ? code : (int)(((uint)code & 0xffff) | 0x80070000);
    }
}

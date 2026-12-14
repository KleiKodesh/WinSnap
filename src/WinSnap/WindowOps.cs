using System;

namespace WinSnap
{
    // Window readback and direct placement (documented Win32 only).
    internal static unsafe class WindowOps
    {
        /// <summary>The visible frame (DWM extended frame bounds), physical px; the window rectangle where DWM cannot say.</summary>
        internal static WsRect? VisibleFrame(IntPtr hwnd)
        {
            WsRect r;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(WsRect)) >= 0) return r;
            return WindowRect(hwnd);
        }

        internal static WsRect? WindowRect(IntPtr hwnd)
        {
            WsRect r;
            return Native.GetWindowRect(hwnd, &r) != 0 ? r : (WsRect?)null;
        }

        /// <summary>The outer rectangle whose visible frame is <paramref name="visible"/>, the invisible borders kept as they are.</summary>
        internal static WsRect OuterForVisible(WsRect visible, WsRect outer, WsRect frame) => new WsRect(
            visible.Left - (frame.Left - outer.Left),
            visible.Top - (frame.Top - outer.Top),
            visible.Right + (outer.Right - frame.Right),
            visible.Bottom + (outer.Bottom - frame.Bottom));

        /// <summary>Moves the window so its visible frame is <paramref name="visible"/> (no activation, z-order kept). A move
        /// across monitors can change the borders with the DPI: then one more correcting move.</summary>
        internal static bool Place(IntPtr hwnd, WsRect visible)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!(WindowRect(hwnd) is WsRect outer) || !(VisibleFrame(hwnd) is WsRect frame)) return false;
                if (frame == visible) return true;
                WsRect o = OuterForVisible(visible, outer, frame);
                if (Native.SetWindowPos(hwnd, IntPtr.Zero, o.Left, o.Top, o.Width, o.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER) == 0) return false;
            }
            return VisibleFrame(hwnd) == visible;
        }

        private static bool Monitor(IntPtr hwnd, out Native.MONITORINFO mi)
        {
            mi = new Native.MONITORINFO { cbSize = (uint)sizeof(Native.MONITORINFO) };
            IntPtr m = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            fixed (Native.MONITORINFO* p = &mi) return m != IntPtr.Zero && Native.GetMonitorInfoW(m, p) != 0;
        }

        internal static WsRect? WorkArea(IntPtr hwnd) => Monitor(hwnd, out var mi) ? mi.rcWork : (WsRect?)null;

        /// <summary>Left (side 0) or right (side 1) half of a work area.</summary>
        internal static WsRect HalfOf(WsRect work, int side)
        {
            int mid = work.Left + work.Width / 2;
            return side == 0 ? new WsRect(work.Left, work.Top, mid, work.Bottom) : new WsRect(mid, work.Top, work.Right, work.Bottom);
        }

        /// <summary>The normal-position rectangle SetWindowPlacement needs to keep <paramref name="bounds"/> where they are:
        /// workspace coordinates (relative to the work area), screen coordinates for a tool window.</summary>
        internal static WsRect NormalPositionFor(WsRect bounds, WsRect monitor, WsRect work, bool toolWindow)
        {
            int dx = toolWindow ? 0 : work.Left - monitor.Left, dy = toolWindow ? 0 : work.Top - monitor.Top;
            return new WsRect(bounds.Left - dx, bounds.Top - dy, bounds.Right - dx, bounds.Bottom - dy);
        }

        /// <summary>Windows forgets the window was snapped and it stays where it is. Null = done (or nothing to do); else the failed step.</summary>
        internal static string Unsnap(IntPtr hwnd)
        {
            if (Native.IsIconic(hwnd) != 0 || Native.IsWindowArranged(hwnd) != true) return null;
            if (!(WindowRect(hwnd) is WsRect bounds)) return "GetWindowRect";
            var wp = new Native.WINDOWPLACEMENT { length = (uint)sizeof(Native.WINDOWPLACEMENT) };
            if (Native.GetWindowPlacement(hwnd, &wp) == 0) return "GetWindowPlacement";
            if (!Monitor(hwnd, out var mi)) return "GetMonitorInfoW";
            bool tool = (Native.GetExStyle(hwnd) & Native.WS_EX_TOOLWINDOW) != 0;
            wp.showCmd = Native.SW_SHOWNOACTIVATE;
            wp.flags = 0;
            wp.rcNormalPosition = NormalPositionFor(bounds, mi.rcMonitor, mi.rcWork, tool);
            return Native.SetWindowPlacement(hwnd, &wp) != 0 ? null : "SetWindowPlacement";
        }
    }
}

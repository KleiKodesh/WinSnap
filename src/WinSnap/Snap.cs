using System;

namespace WinSnap
{
    /// <summary>
    /// Snap windows through Windows' own snap engine. The shell interfaces behind it are UNDOCUMENTED
    /// and may change with any Windows update: always handle <see cref="NoRoute"/> and errors by placing
    /// the window yourself (<see cref="PlaceFallback"/>).
    /// <para>Call from a thread in a single-threaded apartment (a WinForms/WPF UI thread); shell proxies
    /// are kept per thread. Rectangles are the window's visible frame (DWM extended frame bounds) in
    /// physical pixels: the thread must be per-monitor DPI aware, or its coordinates on the window's monitor
    /// must be physical anyway (that monitor not scaled for it).</para>
    /// <para>The same results and rules as the C API (include/winsnap.h); this class is that API for .NET.</para>
    /// </summary>
    public static unsafe class Snap
    {
        /// <summary>Snapped: the frame is in place and Windows reports the window arranged.</summary>
        public const int Ok = 0;
        /// <summary>The shell took the call and the frame is in place, but Windows has not marked it arranged
        /// yet (it can just after the call): check <see cref="IsSnapped"/> on its next WM_WINDOWPOSCHANGED.</summary>
        public const int Pending = 1;
        /// <summary>No snap route on this Windows for this request: place the window yourself.</summary>
        public const int NoRoute = 2;
        public const int Failed = -1, NotSta = -2, BadArg = -3;
        /// <summary>The shell put the window somewhere else than asked.</summary>
        public const int OffZone = -4;
        public const int NotDpiAware = -5;

        public const uint CapAnyZone = 1, CapHalves = 2;

        /// <summary>Move the window into the frame (SetWindowPos) before asking the shell.</summary>
        public const uint PlaceFirst = 1;
        /// <summary><see cref="SnapHalf"/> only: use the Windows 10 halves route even where any-zone exists (testing).</summary>
        public const uint HalvesRoute = 2;

        /// <summary>insertAfter value: keep the window's place in the z-order.</summary>
        public static readonly IntPtr KeepZOrder = new IntPtr(-1);

        public const uint VersionNumber = 0x000100;

        private const int E_INVALIDARG = unchecked((int)0x80070057), E_POINTER = unchecked((int)0x80004003);
        private const int ERROR_INVALID_WINDOW_HANDLE = unchecked((int)0x80070578), ERROR_PROC_NOT_FOUND = unchecked((int)0x8007007F);

        private static int CheckSta(string step)
        {
            int kind, qualifier;
            int hr = Native.CoGetApartmentType(&kind, &qualifier);
            if (hr < 0) return Errors.Fail(NotSta, step, hr, "COM is not initialized on this thread (call CoInitializeEx with COINIT_APARTMENTTHREADED)");
            if (kind != Native.APTTYPE_STA && kind != Native.APTTYPE_MAINSTA)
                return Errors.Fail(NotSta, step, hr, "the calling thread is not in a single-threaded apartment (APTTYPE " + kind + ")");
            return Ok;
        }

        private static int CheckWindow(IntPtr hwnd, string step) =>
            hwnd == IntPtr.Zero || Native.IsWindow(hwnd) == 0 ? Errors.Fail(BadArg, step, ERROR_INVALID_WINDOW_HANDLE, "not a window handle") : Ok;

        // Physical pixels: a per-monitor aware thread, or any thread whose coordinates on the window's
        // monitor are physical (that monitor runs at the DPI the thread is scaled for, e.g. 100%).
        private static int CheckDpi(IntPtr hwnd, string step)
        {
            int? awareness = Native.ThreadDpiAwareness();
            if (awareness == null || awareness >= Native.DPI_AWARENESS_PER_MONITOR_AWARE) return Ok;
            bool? physical = Native.MonitorCoordinatesArePhysical(hwnd);
            if (physical != false) return Ok;
            return Errors.Fail(NotDpiAware, step, 0, "the thread is not per-monitor DPI aware (DPI_AWARENESS " + awareness
                + ") and the window's monitor is scaled for it: rectangles would not be physical pixels");
        }

        /// <summary>Resolves the any-zone route (and, where it is missing, the halves route). Ok, NoRoute or an error.</summary>
        public static int Init()
        {
            Errors.Clear();
            int r = CheckSta("ws_init");
            if (r != Ok) return r;
            r = Shell.SnapRouteReady();
            if (r != 0) return r > 0 ? Ok : r;
            r = Shell.HalvesRouteReady();
            return r > 0 ? Ok : r == 0 ? Errors.Fail(NoRoute, "ws_init", Shell.E_NOINTERFACE, "no snap route on this Windows build") : r;
        }

        /// <summary>Releases this thread's shell proxies.</summary>
        public static void Shutdown() => Shell.ReleaseAll();

        /// <summary>CapAnyZone / CapHalves flags, and the resolved ISnapComponent2 IID ("" if none).
        /// CapHalves is probed (and the per-user type library registered) only where any-zone is missing.</summary>
        public static uint Capabilities(out string snapComponentIid)
        {
            Init();
            Guid? iid = Shell.ResolvedIid;
            snapComponentIid = iid == null ? "" : iid.Value.ToString("B");
            if (iid != null) return CapAnyZone;
            return Shell.HalvesAvailable ? CapHalves : 0;
        }

        /// <summary>Snaps the window so its visible frame (physical px) is <paramref name="frame"/>. insertAfter: a window to go
        /// behind, zero = top, <see cref="KeepZOrder"/> = where it is. Where only halves exist, a frame that is exactly the
        /// left/right half of the work area takes the halves route; any other frame gives NoRoute.</summary>
        public static int SnapToRect(IntPtr hwnd, WsRect frame, IntPtr insertAfter, uint flags)
        {
            Errors.Clear();
            const string step = "ws_snap_to_rect";
            int r = CheckSta(step);
            if (r == Ok) r = CheckWindow(hwnd, step);
            if (r == Ok) r = CheckDpi(hwnd, step);
            if (r != Ok) return r;
            if (frame.Width <= 0 || frame.Height <= 0) return Errors.Fail(BadArg, step, E_INVALIDARG, "empty frame " + frame);
            if (Native.IsIconic(hwnd) != 0) Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            // The shell's own move can land after the call returns: placed first, the window is in its
            // zone at once whatever the shell's timing; the shell then records it as snapped.
            if ((flags & PlaceFirst) != 0 && WindowOps.VisibleFrame(hwnd) != frame) WindowOps.Place(hwnd, frame);
            IntPtr after = insertAfter == KeepZOrder ? Native.GetWindow(hwnd, Native.GW_HWNDPREV) : insertAfter;
            r = Shell.SnapWindowWithZOrder(hwnd, after, frame, out int hr);
            if (r < 0) return r;
            if (r == 0)
            {
                // Where only halves exist, a frame that is exactly a half goes that way.
                if (WindowOps.WorkArea(hwnd) is WsRect work)
                    for (int side = 0; side < 2; side++)
                        if (WindowOps.HalfOf(work, side) == frame) return SnapHalfByShell(hwnd, side);
                return Errors.Fail(NoRoute, step, Shell.E_NOINTERFACE, "no any-zone snap on this Windows build"
                    + (Shell.HalvesAvailable ? "; the halves route takes only the exact left/right half of the work area, frame " + frame : ""));
            }
            if (hr < 0) return Errors.Fail(Failed, "ISnapComponent2.SnapWindowWithZOrder", hr, "frame " + frame);
            return Confirm(hwnd, frame, "ISnapComponent2.SnapWindowWithZOrder");
        }

        private static int Confirm(IntPtr hwnd, WsRect? frame, string step)
        {
            if (frame != null && WindowOps.VisibleFrame(hwnd) is WsRect got && got != frame.Value)
                return Errors.Fail(OffZone, step, 0, "the shell moved the window off its zone: zone " + frame.Value + ", frame " + got);
            return Native.IsWindowArranged(hwnd) == true ? Ok : Pending;
        }

        private static int SnapHalfByShell(IntPtr hwnd, int side)
        {
            int r = Shell.SnapToLocation(hwnd, side, out int hr);
            if (r < 0) return r;
            if (r == 0) return Errors.Fail(NoRoute, "ws_snap_half", Shell.E_NOINTERFACE, "no snap route on this Windows build");
            if (hr < 0) return Errors.Fail(Failed, "ISnapServiceProvider.SnapToLocation", hr, "side " + side);
            return Confirm(hwnd, null, "ISnapServiceProvider.SnapToLocation");
        }

        /// <summary>Snaps the window to the left (side 0) or right (side 1) half of its monitor's work area.</summary>
        public static int SnapHalf(IntPtr hwnd, int side, uint flags)
        {
            Errors.Clear();
            const string step = "ws_snap_half";
            if (side != 0 && side != 1) return Errors.Fail(BadArg, step, E_INVALIDARG, "side " + side + " (0 = left, 1 = right)");
            int r = CheckSta(step);
            if (r == Ok) r = CheckWindow(hwnd, step);
            if (r != Ok) return r;
            if ((flags & HalvesRoute) == 0)
            {
                r = Shell.SnapRouteReady();
                if (r < 0) return r;
                if (r > 0)
                {
                    if (!(WindowOps.WorkArea(hwnd) is WsRect work)) return Errors.Fail(Failed, step, 0, "GetMonitorInfoW failed");
                    return SnapToRect(hwnd, WindowOps.HalfOf(work, side), KeepZOrder, flags);
                }
            }
            if (Native.IsIconic(hwnd) != 0) Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            return SnapHalfByShell(hwnd, side);
        }

        /// <summary>Windows forgets the window was snapped; it stays exactly where it is (SetWindowPlacement with its current
        /// bounds; ShowWindow(SW_RESTORE) would jump it back). Ok also when it was not snapped.</summary>
        public static int Unsnap(IntPtr hwnd)
        {
            Errors.Clear();
            int r = CheckWindow(hwnd, "ws_unsnap");
            if (r != Ok) return r;
            string failedStep = WindowOps.Unsnap(hwnd);
            return failedStep == null ? Ok : Errors.Fail(Failed, failedStep, Native.LastWin32HResult(), "ws_unsnap");
        }

        /// <summary>1 = snapped (IsWindowArranged), 0 = not, negative = error (Failed where Windows lacks IsWindowArranged).</summary>
        public static int IsSnapped(IntPtr hwnd)
        {
            Errors.Clear();
            int r = CheckWindow(hwnd, "ws_is_snapped");
            if (r != Ok) return r;
            bool? arranged = Native.IsWindowArranged(hwnd);
            if (arranged == null) return Errors.Fail(Failed, "IsWindowArranged", ERROR_PROC_NOT_FOUND, "user32 has no IsWindowArranged on this Windows");
            return arranged.Value ? 1 : 0;
        }

        /// <summary>The visible frame (DWM extended frame bounds), physical px.</summary>
        public static int GetFrame(IntPtr hwnd, out WsRect frame)
        {
            Errors.Clear();
            frame = default;
            int r = CheckWindow(hwnd, "ws_get_frame");
            if (r != Ok) return r;
            if (!(WindowOps.VisibleFrame(hwnd) is WsRect f))
                return Errors.Fail(Failed, "GetWindowRect", Native.LastWin32HResult(), "ws_get_frame");
            frame = f;
            return Ok;
        }

        /// <summary>Places the window itself (SetWindowPos, no activation, z-order kept) so its visible frame is <paramref name="frame"/>.</summary>
        public static int PlaceFallback(IntPtr hwnd, WsRect frame)
        {
            Errors.Clear();
            int r = CheckWindow(hwnd, "ws_place_fallback");
            if (r != Ok) return r;
            return WindowOps.Place(hwnd, frame) ? Ok
                : Errors.Fail(Failed, "SetWindowPos", Native.LastWin32HResult(), "frame " + frame + " not reached");
        }

        /// <summary>This thread's last failure: its HRESULT (0 if none) and "step: 0xHRESULT: detail".
        /// The text before the second ':' names the kind of failure.</summary>
        public static int LastError(out string text) => Errors.Last(out text);

        /// <summary>Removes the per-user type-library registration WinSnap wrote (only its own).</summary>
        public static bool Unregister() => TypeLib.Unregister();
    }
}

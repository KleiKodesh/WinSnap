#if WINSNAP_EXPORTS
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WinSnap
{
    // The plain C API of the NativeAOT build (include/winsnap.h): thin wrappers over Snap, cdecl,
    // UTF-16 strings. Exceptions never cross the boundary: they become WS_E_FAILED with the detail.
    public static unsafe class Exports
    {
        private static int Guard(Func<int> body, string step)
        {
            try { return body(); }
            catch (Exception ex) { return Errors.Fail(Snap.Failed, step, ex.HResult, ex.GetType().Name + ": " + ex.Message); }
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_init", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_init() => Guard(Snap.Init, "ws_init");

        [UnmanagedCallersOnly(EntryPoint = "ws_shutdown", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void ws_shutdown()
        {
            try { Snap.Shutdown(); }
            catch (Exception ex) { Errors.Fail(Snap.Failed, "ws_shutdown", ex.HResult, ex.Message); }
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_capabilities", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static uint ws_capabilities(char* iidBuf, uint iidLen)
        {
            string iid = "";
            uint caps = 0;
            try { caps = Snap.Capabilities(out iid); }
            catch (Exception ex) { Errors.Fail(Snap.Failed, "ws_capabilities", ex.HResult, ex.Message); }
            Errors.CopyWide(iid, iidBuf, iidLen);
            return caps;
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_snap_to_rect", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_snap_to_rect(IntPtr hwnd, WsRect* frame, IntPtr insertAfter, uint flags)
        {
            if (frame == null) return Errors.Fail(Snap.BadArg, "ws_snap_to_rect", unchecked((int)0x80004003), "frame is NULL");
            WsRect f = *frame;
            return Guard(() => Snap.SnapToRect(hwnd, f, insertAfter, flags), "ws_snap_to_rect");
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_snap_half", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_snap_half(IntPtr hwnd, int side, uint flags) => Guard(() => Snap.SnapHalf(hwnd, side, flags), "ws_snap_half");

        [UnmanagedCallersOnly(EntryPoint = "ws_unsnap", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_unsnap(IntPtr hwnd) => Guard(() => Snap.Unsnap(hwnd), "ws_unsnap");

        [UnmanagedCallersOnly(EntryPoint = "ws_is_snapped", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_is_snapped(IntPtr hwnd) => Guard(() => Snap.IsSnapped(hwnd), "ws_is_snapped");

        [UnmanagedCallersOnly(EntryPoint = "ws_get_frame", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_get_frame(IntPtr hwnd, WsRect* frame)
        {
            if (frame == null) return Errors.Fail(Snap.BadArg, "ws_get_frame", unchecked((int)0x80004003), "frame is NULL");
            WsRect f = default;
            int r = Guard(() => Snap.GetFrame(hwnd, out f), "ws_get_frame");
            if (r == Snap.Ok) *frame = f;
            return r;
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_place_fallback", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_place_fallback(IntPtr hwnd, WsRect* frame)
        {
            if (frame == null) return Errors.Fail(Snap.BadArg, "ws_place_fallback", unchecked((int)0x80004003), "frame is NULL");
            WsRect f = *frame;
            return Guard(() => Snap.PlaceFallback(hwnd, f), "ws_place_fallback");
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_last_error", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_last_error(char* buf, uint len)
        {
            int hr = Errors.Last(out string text);
            Errors.CopyWide(text, buf, len);
            return hr;
        }

        [UnmanagedCallersOnly(EntryPoint = "ws_unregister", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ws_unregister() => Guard(() => Snap.Unregister() ? 1 : 0, "ws_unregister");

        [UnmanagedCallersOnly(EntryPoint = "ws_version", CallConvs = new[] { typeof(CallConvCdecl) })]
        public static uint ws_version() => Snap.VersionNumber;
    }
}
#endif

/*
 * WinSnap - snap windows through Windows' own snap engine (native DLL: the C# library published with NativeAOT).
 * https://github.com/KleiKodesh/WinSnap  (MIT License)
 *
 * The shell interfaces behind this API are UNDOCUMENTED and may change with any Windows update.
 *
 * Rules:
 *  - Call from a thread in a single-threaded apartment (CoInitializeEx(COINIT_APARTMENTTHREADED)),
 *    else WS_E_NOT_STA. Shell proxies are kept per thread; call ws_shutdown on that thread when done.
 *  - Rectangles are the window's VISIBLE frame (DWM extended frame bounds) in physical pixels:
 *    the thread must be per-monitor DPI aware (V2 recommended), else WS_E_NOT_DPI_AWARE unless the
 *    thread's coordinates on the window's monitor are physical anyway (monitor not scaled for it).
 *  - Strings are UTF-16 (wchar_t). Functions use the C calling convention (cdecl on x86).
 *  - On a result < 0 (and on WS_NO_ROUTE), ws_last_error describes the failure on this thread.
 */
#ifndef WINSNAP_H
#define WINSNAP_H

#include <windows.h>

#ifdef __cplusplus
extern "C" {
#endif

#define WS_OK               0  /* snapped: the frame is in place and Windows reports the window arranged */
#define WS_PENDING          1  /* the shell took the call and the frame is in place, but Windows has not
                                  marked it arranged yet; check ws_is_snapped on its next WM_WINDOWPOSCHANGED */
#define WS_NO_ROUTE         2  /* no snap route on this Windows: place it yourself (ws_place_fallback) */
#define WS_E_FAILED        (-1) /* a call failed: see ws_last_error (HRESULT + step) */
#define WS_E_NOT_STA       (-2)
#define WS_E_BAD_ARG       (-3)
#define WS_E_OFF_ZONE      (-4) /* the shell put the window somewhere else than asked */
#define WS_E_NOT_DPI_AWARE (-5)

#define WS_CAP_ANY_ZONE  0x1u   /* Windows 11 22621+: any rectangle (ISnapComponent2) */
#define WS_CAP_HALVES    0x2u   /* Windows 10 / Windows 11 21H2: left/right halves only (ISnapServiceProvider) */

#define WS_SNAP_PLACE_FIRST   0x1u /* move the window into the frame (SetWindowPos) before asking the shell */
#define WS_SNAP_HALVES_ROUTE  0x2u /* ws_snap_half: use the halves route even where any-zone exists (testing) */

#define WS_KEEP_ZORDER ((HWND)(INT_PTR)-1) /* insert_after: keep the window's place in the z-order */

/* Resolves the snap route for this process (and this thread's proxies). WS_OK, WS_NO_ROUTE or WS_E_*.
   Optional: every call resolves it on first use. Setup measured at 6-70 ms once. */
int __cdecl ws_init(void);

/* Releases this thread's shell proxies. */
void __cdecl ws_shutdown(void);

/* WS_CAP_* flags. Writes the resolved ISnapComponent2 IID ("{...}", "" if none) into iid_buf.
   WS_CAP_HALVES is probed (and the per-user type library registered) only where any-zone is missing. */
unsigned int __cdecl ws_capabilities(wchar_t *iid_buf, unsigned int iid_len);

/* Snaps hwnd so its visible frame is *frame (physical px). insert_after: a window to go behind, NULL = top,
   WS_KEEP_ZORDER = where it is now. flags: WS_SNAP_PLACE_FIRST. Where only halves exist, a frame that is
   exactly the left/right half of the work area takes the halves route; any other frame gives WS_NO_ROUTE. */
int __cdecl ws_snap_to_rect(HWND hwnd, const RECT *frame, HWND insert_after, unsigned int flags);

/* Snaps hwnd to the left (side 0) or right (side 1) half of its monitor's work area. */
int __cdecl ws_snap_half(HWND hwnd, int side, unsigned int flags);

/* Windows forgets the window was snapped; it stays exactly where it is (SetWindowPlacement with its
   current bounds; ShowWindow(SW_RESTORE) would jump it back). WS_OK also when it was not snapped. */
int __cdecl ws_unsnap(HWND hwnd);

/* 1 = snapped (IsWindowArranged), 0 = not, WS_E_* on failure (WS_E_FAILED where Windows lacks IsWindowArranged). */
int __cdecl ws_is_snapped(HWND hwnd);

/* The visible frame (DWM extended frame bounds) in physical px. */
int __cdecl ws_get_frame(HWND hwnd, RECT *frame);

/* Places hwnd itself (SetWindowPos, no activation, z-order kept) so its visible frame is *frame. */
int __cdecl ws_place_fallback(HWND hwnd, const RECT *frame);

/* HRESULT of this thread's last failure (0 if none). Writes "step: 0xHRESULT: detail" into buf
   (cut to fit, NUL-terminated; buf may be NULL). The text before the second ':' names the kind of failure. */
HRESULT __cdecl ws_last_error(wchar_t *buf, unsigned int len);

/* Removes the per-user type-library registration WinSnap wrote (only its own). 1 = removed something. */
int __cdecl ws_unregister(void);

/* 0x00MMmmpp, e.g. 0x000100 = 0.1.0 */
unsigned int __cdecl ws_version(void);

#ifdef __cplusplus
}
#endif

#endif /* WINSNAP_H */

# WinSnap

Snap windows through **Windows' own snap engine**, from .NET (a C# library for .NET Framework 4.8 and .NET 10)
or from any language through a plain C API (the same code published with NativeAOT as a native `winsnap.dll`).
A window snapped this way is snapped as far as Windows is concerned: `IsWindowArranged` is true,
dragging it away restores its pre-snap size, and it takes part in Windows snap behavior.

> **Warning:** the shell interfaces used here are **undocumented and may change with any Windows update**.
> Always handle `WS_NO_ROUTE` / errors by placing the window yourself (`ws_place_fallback`).

## Support

| Windows | Route | Status |
|---|---|---|
| Windows 11 26100.4202+, 26200, 26300, 28000 | any zone (ISnapComponent2 `1da3501e-...`) | live-verified on 26300 (x64 processes, .NET Framework 4.8 and .NET 10) |
| Windows 11 26100.1 | any zone (`013c1002-...`) | IID from research, not live-tested |
| Windows 11 22621.6060+, 22631 | any zone (`5e9e5234-...`) | IID from research, not live-tested |
| Windows 11 22621.4317 | any zone (`552e606d-...`) | IID from research, not live-tested |
| Windows 11 22621.317-.2428 | any zone (`35599429-...`) | IID from research, not live-tested |
| Windows 10, Windows 11 21H2 | left/right halves (ISnapServiceProvider) | halves route live-verified on Windows 11 26300 only; **not live-tested on Windows 10** |
| anything else | none | `WS_NO_ROUTE` |

Live-tested on 26300 in x64 processes: the managed library on .NET Framework 4.8 and .NET 10, and the NativeAOT
`winsnap-x64.dll` from a C caller (both routes, unsnap; its TYPELIB resource survives AOT). The x86 and arm64 NativeAOT DLLs
are built and checked in CI (exports) but **not live-tested**.

## How it works

* **Any zone (Windows 11):** `CoCreateInstance(CLSID_ImmersiveShell {c2f03a33-21f5-47fa-b4bb-156362a2f239}, CLSCTX_LOCAL_SERVER)`
  → `IServiceProvider::QueryService(SID {4128efbd-072b-4d9c-ad0f-37a7e12dd9ab}, ISnapComponent2)`
  → vtable slot 7 `SnapWindowWithZOrder(UINT64 hwnd, UINT64 insertAfter, Windows.Foundation.Rect, INT32 options = 2)`.
  The rect is the visible frame in physical pixels. The IIDs above are tried newest first; the one that works is kept for the process.
* **Halves (Windows 10):** `QueryService(SID {fff59320-db70-4865-8fed-8b502d692f12}, ISnapServiceProvider {f5bca281-598d-4411-a252-74a25d86fc95})`
  slot 3 `SnapToLocation(IApplicationView*, location 0/1, flags 2, RECT*)`; the view comes from
  `IApplicationViewCollection {1841c6d7-4f9d-42c0-af41-8747538f10e5}` slot 6 `GetViewForHwnd`.
  Windows ships no proxy for ISnapServiceProvider, so WinSnap registers a **type library per user**
  (`HKCU\Software\Classes\Interface\{f5bca281-...}` → universal marshaler; `HKCU\Software\Classes\TypeLib\{07df6997-9d4b-4a7a-a032-0c9b96abcb18}`).
  The type library is a Win32 resource of `WinSnap.dll` (`TYPELIB 1` = 32-bit, `2` = 64-bit, from `tlb/winsnap.res`), registered
  as `<dll>\N`, so nothing extra ships. Where the loaded image carries no such resource (checked at run time), the matching
  `.tlb` (also embedded as a managed resource) is written beside the DLL once and that file is registered.
  An interface that already has a proxy registered by someone else is left alone. `ws_unregister` removes WinSnap's entries.
  The registered path is the DLL that last registered; two apps at different paths re-register on use.
* Raw vtable calls through C# function pointers, no built-in COM interop: one code path for .NET Framework and NativeAOT.
* **Readback / unsnap** (documented Win32): `IsWindowArranged`, `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`;
  unsnap = `SetWindowPlacement` in the normal state with the current bounds (workspace coordinates; screen coordinates for tool windows),
  which clears the snap without moving the window (`ShowWindow(SW_RESTORE)` would jump it back).

The DLL never moves the window itself: the shell does. Its move can land just after the call returns, so a `WS_PENDING`
result means the shell took the call but the window is not yet arranged in the frame: check `ws_is_snapped` and
`ws_get_frame` on its next `WM_WINDOWPOSCHANGED`. Place it yourself (`ws_place_fallback`) only on `WS_NO_ROUTE` or an error.
Proxies are kept per thread and re-acquired once after an explorer restart (`RPC_E_DISCONNECTED` / `RPC_S_SERVER_UNAVAILABLE`).
No results are cached. Measured on 26300: setup about 20 ms once, each snap 3-17 ms (halves route 4-37 ms).

## Use

Requirements: the calling thread is **STA** (`NotSta` / `WS_E_NOT_STA` otherwise) and **per-monitor DPI aware**
(`NotDpiAware` otherwise, unless the thread's coordinates on the window's monitor are physical anyway: its rectangle matches the monitor's display mode).

.NET (ProjectReference to `src/WinSnap/WinSnap.csproj`, or the managed DLL from the release):

```csharp
var zone = new WsRect(0, 0, 960, 1040);           // visible frame, physical px
int r = Snap.SnapToRect(hwnd, zone, Snap.KeepZOrder, 0);
if (r == Snap.NoRoute || r < 0) { Snap.LastError(out string why); Snap.PlaceFallback(hwnd, zone); }
```

C / any language (native DLL from the release, renamed `winsnap.dll`; header [`include/winsnap.h`](include/winsnap.h)):

```c
RECT zone = { 0, 0, 960, 1040 };
int r = ws_snap_to_rect(hwnd, &zone, WS_KEEP_ZORDER, 0);
if (r == WS_NO_ROUTE || r < 0) {
    wchar_t why[512]; ws_last_error(why, 512);    // "step: 0xHRESULT: detail"
    ws_place_fallback(hwnd, &zone);
}
```

Results: `Ok`/`WS_OK` 0, `Pending` 1 (the shell took it; its move and arranged mark land on a following WM_WINDOWPOSCHANGED), `NoRoute` 2,
errors < 0 (`Failed`, `NotSta`, `BadArg`, `OffZone`, `NotDpiAware`). The C API is in the header; the .NET API is `WinSnap.Snap`.

## Build

```
dotnet build src/WinSnap                                   # managed library, net48 + net10.0-windows
dotnet test tests/WinSnap.Tests                            # unit tests, no shell needed
dotnet publish src/WinSnap -f net10.0-windows -r win-x64   # NativeAOT DLL (also win-x86, win-arm64)
tests/LiveCheck/bin/Debug/net48/LiveCheck.exe              # live check: opens two windows, desktop only
```

`tlb/build.cmd` rebuilds the committed type libraries and `winsnap.res` (midl, rc).

CI (GitHub Actions, `windows-latest`) runs the unit tests on both frameworks, publishes the three NativeAOT DLLs, checks
their 12 exports and calls a few of them. The live check cannot run there: Windows Server runners have no snap shell.
Tagging `v*` attaches the DLLs to a GitHub Release.

## License

MIT

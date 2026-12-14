# Changelog

## Unreleased

- The last error always belongs to the last call (cleared at each entry; every NoRoute says why).
- DPI check compares the monitor with its real display mode (DPI values are virtualized for DPI-unaware threads).
- Win32 error codes read with SetLastError + GetLastWin32Error (the runtime can overwrite GetLastError).

## 0.1.0 - 2026-12-14

- First release. C# library (net48, net10.0-windows) and a NativeAOT C API (x64, x86, arm64):
  snap to any zone (Windows 11), halves (Windows 10 route), unsnap without moving, snapped-state and frame readback,
  direct placement fallback, capabilities, per-thread last error with HRESULT and step, type-library unregistration.

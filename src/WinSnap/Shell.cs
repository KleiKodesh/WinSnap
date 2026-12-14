using System;
using System.Runtime.InteropServices;
using System.Text;

namespace WinSnap
{
    // The shell's private snap interfaces (UNDOCUMENTED; may change with any Windows update).
    //
    // Windows 11 (22621+): ImmersiveShell -> QueryService(SID_SnapComponent, ISnapComponent2)
    //   slot 7 SnapWindowWithZOrder(UINT64 hwnd, UINT64 insertAfter, Windows.Foundation.Rect, INT32 options).
    // Windows 10 / Windows 11 21H2: QueryService(SID_SnapServiceProvider, ISnapServiceProvider)
    //   slot 3 SnapToLocation(IApplicationView*, INT32 location, INT32 flags, RECT*), the view from
    //   IApplicationViewCollection slot 6 GetViewForHwnd.
    //
    // Raw vtable calls through function pointers (no built-in COM interop): the same code runs on
    // .NET Framework and under NativeAOT. Proxies are kept per thread (they belong to that thread's
    // apartment) until Shutdown or an explorer restart; which ISnapComponent2 IID works is resolved
    // once per process. No results are ever kept.
    internal static unsafe class Shell
    {
        internal static readonly Guid ClsidImmersiveShell = new Guid("c2f03a33-21f5-47fa-b4bb-156362a2f239");
        internal static readonly Guid IidServiceProvider = new Guid("6d5140c1-7436-11ce-8034-00aa006009fa");
        internal static readonly Guid SidSnapComponent = new Guid("4128efbd-072b-4d9c-ad0f-37a7e12dd9ab");
        internal static readonly Guid SidSnapServiceProvider = new Guid("fff59320-db70-4865-8fed-8b502d692f12");
        internal static readonly Guid IidSnapServiceProvider = new Guid("f5bca281-598d-4411-a252-74a25d86fc95");
        internal static readonly Guid IidApplicationViewCollection = new Guid("1841c6d7-4f9d-42c0-af41-8747538f10e5");
        // IApplicationView {372e1d3b-38d3-42e4-a15b-8ab2b178f513}: Windows has its proxy; named in tlb/winsnap.idl.

        /// <summary>ISnapComponent2 per Windows build, newest first; the first QueryService accepts is used.</summary>
        internal static readonly (Guid Iid, string Builds)[] SnapComponentIids =
        {
            (new Guid("1da3501e-cf8d-5263-a3c5-7f0e104a514a"), "26100.4202+, 26200, 26300, 28000"),
            (new Guid("013c1002-0e08-58b5-ae98-dcf94a99e472"), "26100.1"),
            (new Guid("5e9e5234-68b0-59eb-92a9-b3676447192b"), "22621.6060+, 22631"),
            (new Guid("552e606d-c9c1-5889-8c4d-51de874f6eff"), "22621.4317"),
            (new Guid("35599429-ed7e-5383-bdbe-66e4ac7af3f4"), "22621.317-22621.2428"),
        };

        private const int QueryServiceSlot = 3, SnapWindowWithZOrderSlot = 7, SnapToLocationSlot = 3, GetViewForHwndSlot = 6;
        private const int SnapOptions = 2, SnapToLocationFlags = 2;
        internal const int RPC_E_DISCONNECTED = unchecked((int)0x80010108), RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
        internal const int E_NOINTERFACE = unchecked((int)0x80004002);

        [StructLayout(LayoutKind.Sequential)]
        internal struct WinRtRect { public float X, Y, Width, Height; }

        // Process-wide route resolution (not results).
        private const int Unknown = -1, None = -2;
        private static volatile int _snapIid = Unknown; // index into SnapComponentIids, or Unknown/None
        private static volatile int _halves = Unknown;  // 1 = available, or Unknown/None

        // This thread's proxies.
        [ThreadStatic] private static IntPtr _snapComponent;
        [ThreadStatic] private static IntPtr _snapService;
        [ThreadStatic] private static IntPtr _viewCollection;

        internal static Guid? ResolvedIid => _snapIid >= 0 ? SnapComponentIids[_snapIid].Iid : (Guid?)null;
        internal static bool HalvesAvailable => _halves == 1;

        internal static void ReleaseAll()
        {
            IntPtr a = _snapComponent, b = _snapService, c = _viewCollection;
            _snapComponent = _snapService = _viewCollection = IntPtr.Zero;
            Native.Release(a);
            Native.Release(b);
            Native.Release(c);
        }

        // A new IServiceProvider of the immersive shell (caller releases); zero = failed (last error set).
        private static IntPtr ShellProvider()
        {
            Guid clsid = ClsidImmersiveShell, iid = IidServiceProvider;
            IntPtr p;
            int hr = Native.CoCreateInstance(&clsid, IntPtr.Zero, Native.CLSCTX_LOCAL_SERVER, &iid, &p);
            if (hr < 0 || p == IntPtr.Zero)
            {
                // The shell may be restarting: a failure now, not "no route" for the process.
                Errors.Fail(Snap.Failed, "CoCreateInstance(ImmersiveShell)", hr, "the shell is not reachable (explorer not running or restarting)");
                return IntPtr.Zero;
            }
            return p;
        }

        private static int QueryService(IntPtr provider, Guid sid, Guid iid, out IntPtr result)
        {
            IntPtr r;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, IntPtr*, int>)Native.Slot(provider, QueryServiceSlot))(provider, &sid, &iid, &r);
            result = r;
            return hr;
        }

        /// <summary>The kept ISnapComponent2, created on first use. Ok = 1 there, 0 no route; negative = Snap error code.</summary>
        private static int SnapComponent(out IntPtr component)
        {
            component = _snapComponent;
            if (component != IntPtr.Zero) return 1;
            if (_snapIid == None) return 0;
            IntPtr provider = ShellProvider();
            if (provider == IntPtr.Zero) return Snap.Failed;
            try
            {
                if (_snapIid >= 0)
                {
                    Guid iid = SnapComponentIids[_snapIid].Iid;
                    int hr = QueryService(provider, SidSnapComponent, iid, out component);
                    if (hr >= 0 && component != IntPtr.Zero) { _snapComponent = component; return 1; }
                    return Errors.Fail(Snap.Failed, "QueryService(ISnapComponent2)", hr, "IID " + iid + " failed after it had worked");
                }
                var tried = new StringBuilder();
                for (int i = 0; i < SnapComponentIids.Length; i++)
                {
                    int hr = QueryService(provider, SidSnapComponent, SnapComponentIids[i].Iid, out component);
                    if (hr >= 0 && component != IntPtr.Zero) { _snapIid = i; _snapComponent = component; return 1; }
                    tried.Append(' ').Append(SnapComponentIids[i].Iid).Append("=0x").Append(hr.ToString("X8"));
                }
                _snapIid = None;
                Errors.Fail(Snap.NoRoute, "QueryService(ISnapComponent2)", E_NOINTERFACE, "no known ISnapComponent2 on this Windows build; tried:" + tried);
                return 0;
            }
            finally { Native.Release(provider); }
        }

        private static bool IsDisconnect(int hr) => hr == RPC_E_DISCONNECTED || hr == RPC_S_SERVER_UNAVAILABLE;

        /// <summary>1 = the any-zone route is there, 0 = not, negative = Snap error code.</summary>
        internal static int SnapRouteReady() => SnapComponent(out _);

        /// <summary>SnapWindowWithZOrder. Returns 1 with the shell's HRESULT, 0 = no route, negative = error code.</summary>
        internal static int SnapWindowWithZOrder(IntPtr hwnd, IntPtr insertAfter, WsRect frame, out int hr)
        {
            hr = 0;
            var rect = new WinRtRect { X = frame.Left, Y = frame.Top, Width = frame.Width, Height = frame.Height };
            for (int attempt = 0; ; attempt++)
            {
                int ready = SnapComponent(out IntPtr comp);
                if (ready <= 0) return ready;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong, WinRtRect, int, int>)Native.Slot(comp, SnapWindowWithZOrderSlot))(
                    comp, (ulong)hwnd.ToInt64(), (ulong)insertAfter.ToInt64(), rect, SnapOptions);
                // Explorer restarted: the kept proxy is dead. Get a new one, once.
                if (IsDisconnect(hr) && attempt == 0) { ReleaseAll(); continue; }
                return 1;
            }
        }

        /// <summary>Proxies for the halves route. 1 = there, 0 = no route, negative = error code.</summary>
        private static int HalvesProxies(out IntPtr service, out IntPtr views)
        {
            service = _snapService;
            views = _viewCollection;
            if (service != IntPtr.Zero && views != IntPtr.Zero) return 1;
            if (_halves == None) return 0;
            int reg = TypeLib.EnsureRegistered(out string what);
            if (reg != 0) return Errors.Fail(Snap.Failed, "RegisterTypeLib(ISnapServiceProvider)", Native.HResultFromWin32(reg), what);
            IntPtr provider = ShellProvider();
            if (provider == IntPtr.Zero) return Snap.Failed;
            int hr1 = QueryService(provider, SidSnapServiceProvider, IidSnapServiceProvider, out service);
            int hr2 = QueryService(provider, IidApplicationViewCollection, IidApplicationViewCollection, out views);
            Native.Release(provider);
            if (hr1 < 0 || service == IntPtr.Zero || hr2 < 0 || views == IntPtr.Zero)
            {
                Native.Release(service);
                Native.Release(views);
                bool first = hr1 < 0 || service == IntPtr.Zero;
                service = views = IntPtr.Zero;
                _halves = None;
                Errors.Fail(Snap.NoRoute, first ? "QueryService(ISnapServiceProvider)" : "QueryService(IApplicationViewCollection)",
                    first ? hr1 : hr2, "no halves route on this Windows build");
                return 0;
            }
            _halves = 1;
            _snapService = service;
            _viewCollection = views;
            return 1;
        }

        /// <summary>1 = the halves route is there, 0 = not, negative = error code.</summary>
        internal static int HalvesRouteReady() => HalvesProxies(out _, out _);

        /// <summary>SnapToLocation (0 = left, 1 = right). Returns 1 with the shell's HRESULT, 0 = no route, negative = error code.</summary>
        internal static int SnapToLocation(IntPtr hwnd, int location, out int hr)
        {
            hr = 0;
            for (int attempt = 0; ; attempt++)
            {
                int ready = HalvesProxies(out IntPtr service, out IntPtr views);
                if (ready <= 0) return ready;
                IntPtr view;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Native.Slot(views, GetViewForHwndSlot))(views, hwnd, &view);
                if (IsDisconnect(hr) && attempt == 0) { ReleaseAll(); continue; }
                if (hr < 0 || view == IntPtr.Zero)
                    return Errors.Fail(Snap.Failed, "IApplicationViewCollection.GetViewForHwnd", hr, "the shell has no view for this window (not a top-level app window?)");
                WsRect rect = default;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, int, WsRect*, int>)Native.Slot(service, SnapToLocationSlot))(
                    service, view, location, SnapToLocationFlags, &rect);
                Native.Release(view);
                if (IsDisconnect(hr) && attempt == 0) { ReleaseAll(); continue; }
                return 1;
            }
        }
    }
}

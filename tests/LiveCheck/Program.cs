using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using WinSnap;

// Live check: opens two windows of its own, snaps them through Windows' snap engine (halves, quarters,
// thirds; the halves route forced), unsnaps, prints what Windows reports, closes them.
// Usage: LiveCheck.exe                 -> the managed library (WinSnap.Snap)
//        LiveCheck.exe --native <dll>  -> the NativeAOT DLL through its C exports (ws_*)
// Exit: 0 = LIVE OK, 1 = LIVE FAILED, 2 = LIVE CANNOT-RUN (no snap shell on this machine/session).
internal static class Program
{
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryW(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr mod, string name);
    [DllImport("kernel32.dll")] private static extern bool IsWow64Process2(IntPtr proc, out ushort processMachine, out ushort nativeMachine);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();

    // The API under test: the managed class or the native DLL's exports, same results.
    private interface IApi
    {
        int Init(); void Shutdown(); uint Caps(out string iid);
        int SnapToRect(IntPtr h, WsRect r, IntPtr after, uint flags); int SnapHalf(IntPtr h, int side, uint flags);
        int Unsnap(IntPtr h); int IsSnapped(IntPtr h); int GetFrame(IntPtr h, out WsRect r); string Err();
    }

    private sealed class Managed : IApi
    {
        public int Init() => Snap.Init();
        public void Shutdown() => Snap.Shutdown();
        public uint Caps(out string iid) => Snap.Capabilities(out iid);
        public int SnapToRect(IntPtr h, WsRect r, IntPtr after, uint flags) => Snap.SnapToRect(h, r, after, flags);
        public int SnapHalf(IntPtr h, int side, uint flags) => Snap.SnapHalf(h, side, flags);
        public int Unsnap(IntPtr h) => Snap.Unsnap(h);
        public int IsSnapped(IntPtr h) => Snap.IsSnapped(h);
        public int GetFrame(IntPtr h, out WsRect r) => Snap.GetFrame(h, out r);
        public string Err() { Snap.LastError(out string t); return t; }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DInt();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DVoid();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)] private delegate uint DCaps(StringBuilder b, uint n);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DSnapRect(IntPtr h, ref WsRect r, IntPtr after, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DSnapHalf(IntPtr h, int side, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DHwnd(IntPtr h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DFrame(IntPtr h, out WsRect r);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)] private delegate int DErr(StringBuilder b, uint n);

    private sealed class NativeDll : IApi
    {
        private readonly IntPtr _m;
        private T F<T>(string name) where T : class
        {
            IntPtr p = GetProcAddress(_m, name);
            if (p == IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }
        public NativeDll(string path)
        {
            _m = LoadLibraryW(path);
            if (_m == IntPtr.Zero) throw new DllNotFoundException(path + " (Win32 error " + Marshal.GetLastWin32Error() + ")");
            Console.WriteLine($"native DLL: {path} version=0x{(uint)F<DInt>("ws_version")():X6}");
        }
        public int Init() => F<DInt>("ws_init")();
        public void Shutdown() => F<DVoid>("ws_shutdown")();
        public uint Caps(out string iid) { var b = new StringBuilder(64); uint c = F<DCaps>("ws_capabilities")(b, 64); iid = b.ToString(); return c; }
        public int SnapToRect(IntPtr h, WsRect r, IntPtr after, uint flags) => F<DSnapRect>("ws_snap_to_rect")(h, ref r, after, flags);
        public int SnapHalf(IntPtr h, int side, uint flags) => F<DSnapHalf>("ws_snap_half")(h, side, flags);
        public int Unsnap(IntPtr h) => F<DHwnd>("ws_unsnap")(h);
        public int IsSnapped(IntPtr h) => F<DHwnd>("ws_is_snapped")(h);
        public int GetFrame(IntPtr h, out WsRect r) => F<DFrame>("ws_get_frame")(h, out r);
        public string Err() { var b = new StringBuilder(512); F<DErr>("ws_last_error")(b, 512); return b.ToString(); }
    }

    private static void Pump(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
    }

    private static string Machine(ushort m) => m switch { 0 => "native", 0x14c => "x86", 0x8664 => "x64", 0xAA64 => "arm64", _ => "0x" + m.ToString("X") };

    private static void PrintEnvironment()
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            Console.WriteLine($"os: {k?.GetValue("ProductName")} ({k?.GetValue("InstallationType")}) {k?.GetValue("DisplayVersion")} build {k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")}");
        string machines = "?";
        try { if (IsWow64Process2(GetCurrentProcess(), out ushort pm, out ushort nm)) machines = $"process={Machine(pm)} os={Machine(nm)}"; } catch (EntryPointNotFoundException) { }
        Console.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture} ({machines})");
        Console.WriteLine($"session: id={Process.GetCurrentProcess().SessionId} interactive={Environment.UserInteractive} remote={GetSystemMetrics(0x1000) != 0} monitors={Screen.AllScreens.Length}");
        foreach (var s in Screen.AllScreens) Console.WriteLine($"  monitor {s.DeviceName} bounds={s.Bounds} work={s.WorkingArea} primary={s.Primary}");
        Console.WriteLine($"explorer running: {Process.GetProcessesByName("explorer").Length > 0}");
        // CLSID_ImmersiveShell: the shell object that serves the snap services.
        string immersive;
        try
        {
            object o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2F03A33-21F5-47FA-B4BB-156362A2F239"), true));
            immersive = "yes"; Marshal.ReleaseComObject(o);
        }
        catch (Exception e) { immersive = "no (" + e.GetType().Name + " 0x" + Marshal.GetHRForException(e).ToString("X8") + ")"; }
        Console.WriteLine($"ImmersiveShell: {immersive}");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4)); // per-monitor v2, before any window
        PrintEnvironment();
        IApi api = args.Length >= 2 && args[0] == "--native" ? new NativeDll(args[1]) : new Managed();
        Console.WriteLine($"api: {(api is Managed ? "managed WinSnap.Snap" : "native ws_* exports")}");

        Form Make(string title)
        {
            var f = new Form { Text = title, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 200, 600, 400), ShowInTaskbar = true };
            f.Show();
            return f;
        }
        Form a = Make("WinSnap live A"), b = Make("WinSnap live B");
        bool ok = true;
        int exit;
        try
        {
            Pump(300);
            var sw = Stopwatch.StartNew();
            int init = api.Init();
            double setup = sw.Elapsed.TotalMilliseconds;
            uint caps = api.Caps(out string iid);
            string route = (caps & Snap.CapAnyZone) != 0 ? "any-zone (ISnapComponent2)" : (caps & Snap.CapHalves) != 0 ? "halves (ISnapServiceProvider)" : "none";
            Console.WriteLine($"init={init} ({setup:F1} ms) caps={caps} route={route} iid={(iid.Length > 0 ? iid : "-")} {(init != 0 ? api.Err() : "")}");
            if (caps == 0)
            {
                Console.WriteLine("LIVE CANNOT-RUN: no snap route in this session (the shell offers no snap service here; not a WinSnap result)");
                return 2;
            }
            bool anyZone = (caps & Snap.CapAnyZone) != 0;

            Rectangle w = Screen.FromHandle(a.Handle).WorkingArea;
            int X(int n, int d) => w.Left + w.Width * n / d;
            int Y(int n, int d) => w.Top + w.Height * n / d;
            var zones = new (string name, WsRect r, bool half)[]
            {
                ("left half", new WsRect(w.Left, w.Top, X(1, 2), w.Bottom), true),
                ("right half", new WsRect(X(1, 2), w.Top, w.Right, w.Bottom), true),
                ("top-left quarter", new WsRect(w.Left, w.Top, X(1, 2), Y(1, 2)), false),
                ("top-right quarter", new WsRect(X(1, 2), w.Top, w.Right, Y(1, 2)), false),
                ("bottom-left quarter", new WsRect(w.Left, Y(1, 2), X(1, 2), w.Bottom), false),
                ("bottom-right quarter", new WsRect(X(1, 2), Y(1, 2), w.Right, w.Bottom), false),
                ("left third", new WsRect(w.Left, w.Top, X(1, 3), w.Bottom), false),
                ("middle third", new WsRect(X(1, 3), w.Top, X(2, 3), w.Bottom), false),
                ("right third", new WsRect(X(2, 3), w.Top, w.Right, w.Bottom), false),
            };
            int i = 0;
            foreach (var (name, z, half) in zones)
            {
                Form f = (i++ % 2 == 0) ? a : b;
                f.Activate();
                sw.Restart();
                int r = api.SnapToRect(f.Handle, z, Snap.KeepZOrder, Snap.PlaceFirst);
                double ms = sw.Elapsed.TotalMilliseconds;
                string err = r < 0 || r == Snap.NoRoute ? api.Err() : "";
                Pump(300);
                api.GetFrame(f.Handle, out WsRect got);
                int arranged = api.IsSnapped(f.Handle);
                bool pass = anyZone || half
                    ? (r == Snap.Ok || r == Snap.Pending) && arranged == 1 && got == z
                    : r == Snap.NoRoute; // halves-only Windows: any other zone must say "no route"
                Console.WriteLine($"[{(pass ? "PASS" : "FAIL")}] snap {name} {z}: result={r} ({ms:F1} ms) arranged={arranged} frame={got} frame==zone={got == z} {err}");
                ok &= pass;

                api.GetFrame(f.Handle, out WsRect before);
                int u = api.Unsnap(f.Handle);
                Pump(150);
                api.GetFrame(f.Handle, out WsRect after);
                bool upass = u == Snap.Ok && api.IsSnapped(f.Handle) == 0 && before == after;
                Console.WriteLine($"[{(upass ? "PASS" : "FAIL")}] unsnap after {name}: result={u} arranged={api.IsSnapped(f.Handle)} stayed={before == after}");
                ok &= upass;
            }
            foreach (var (f, side) in new[] { (a, 0), (b, 1) })
            {
                f.Activate();
                sw.Restart();
                int r = api.SnapHalf(f.Handle, side, Snap.HalvesRoute);
                double ms = sw.Elapsed.TotalMilliseconds;
                string err = r < 0 || r == Snap.NoRoute ? api.Err() : "";
                Pump(400);
                api.GetFrame(f.Handle, out WsRect got);
                int arranged = api.IsSnapped(f.Handle);
                bool pass = r >= 0 && r != Snap.NoRoute && arranged == 1 && got == zones[side].r;
                Console.WriteLine($"[{(pass ? "PASS" : "FAIL")}] halves route forced: side={side} result={r} ({ms:F1} ms) arranged={arranged} frame==half={got == zones[side].r} {err}");
                ok &= pass;
                int u = api.Unsnap(f.Handle);
                Pump(150);
                bool upass = u == Snap.Ok && api.IsSnapped(f.Handle) == 0;
                Console.WriteLine($"[{(upass ? "PASS" : "FAIL")}] unsnap after halves route side={side}: arranged={api.IsSnapped(f.Handle)}");
                ok &= upass;
            }
            exit = ok ? 0 : 1;
        }
        finally
        {
            foreach (var f in new[] { a, b }) { api.Unsnap(f.Handle); f.Close(); f.Dispose(); }
            api.Shutdown();
        }
        Console.WriteLine(exit == 0 ? "LIVE OK" : "LIVE FAILED");
        return exit;
    }
}

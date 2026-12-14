using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WinSnap;

internal static class Program
{
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

    private static void Pump(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
    }

    private static string Err() { Snap.LastError(out string t); return t; }

    [STAThread]
    private static int Main()
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4)); // per-monitor v2, before any window
        Form Make(string title)
        {
            var f = new Form { Text = title, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 200, 600, 400), ShowInTaskbar = true };
            f.Show();
            return f;
        }
        Form a = Make("WinSnap live A"), b = Make("WinSnap live B");
        bool ok = true;
        try
        {
            Pump(300);
            var sw = Stopwatch.StartNew();
            int init = Snap.Init();
            double setup = sw.Elapsed.TotalMilliseconds;
            uint caps = Snap.Capabilities(out string iid);
            Console.WriteLine($"runtime={RuntimeInformation.FrameworkDescription} {IntPtr.Size * 8}-bit init={init} ({setup:F1} ms) caps={caps} iid={iid} {(init != 0 ? Err() : "")}");
            Screen s = Screen.FromHandle(a.Handle);
            Rectangle w = s.WorkingArea;
            int mid = w.Left + w.Width / 2;
            WsRect[] zones = { new WsRect(w.Left, w.Top, mid, w.Bottom), new WsRect(mid, w.Top, w.Right, w.Bottom) };
            foreach (var (f, z) in new[] { (a, zones[0]), (b, zones[1]) })
            {
                sw.Restart();
                int r = Snap.SnapToRect(f.Handle, z, Snap.KeepZOrder, Snap.PlaceFirst);
                double ms = sw.Elapsed.TotalMilliseconds;
                Pump(250);
                Snap.GetFrame(f.Handle, out WsRect got);
                int arranged = Snap.IsSnapped(f.Handle);
                Console.WriteLine($"any-zone: result={r} ({ms:F1} ms) arranged={arranged} frame==zone={got == z} {(r < 0 || r == Snap.NoRoute ? Err() : "")}");
                ok &= (r == Snap.Ok || r == Snap.Pending) && arranged == 1 && got == z;
            }
            foreach (var f in new[] { a, b })
            {
                Snap.GetFrame(f.Handle, out WsRect before);
                Snap.Unsnap(f.Handle);
                Pump(150);
                Snap.GetFrame(f.Handle, out WsRect after);
                Console.WriteLine($"unsnap: arranged={Snap.IsSnapped(f.Handle)} stayed={before == after}");
                ok &= Snap.IsSnapped(f.Handle) == 0 && before == after;
            }
            foreach (var (f, side) in new[] { (a, 1), (b, 0) })
            {
                sw.Restart();
                int r = Snap.SnapHalf(f.Handle, side, Snap.HalvesRoute);
                double ms = sw.Elapsed.TotalMilliseconds;
                Pump(400);
                Snap.GetFrame(f.Handle, out WsRect got);
                Console.WriteLine($"halves route: side={side} result={r} ({ms:F1} ms) arranged={Snap.IsSnapped(f.Handle)} frame==half={got == zones[side]} {(r < 0 || r == Snap.NoRoute ? Err() : "")}");
                ok &= r >= 0 && r != Snap.NoRoute && Snap.IsSnapped(f.Handle) == 1;
            }
        }
        finally
        {
            foreach (var f in new[] { a, b }) { Snap.Unsnap(f.Handle); f.Close(); f.Dispose(); }
            Snap.Shutdown();
        }
        Console.WriteLine(ok ? "LIVE OK" : "LIVE FAILED");
        return ok ? 0 : 1;
    }
}

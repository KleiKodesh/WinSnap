using System;
using System.Threading;
using WinSnap;
using Xunit;

public class Tests
{
    [Fact]
    public void ErrorTextHasStepAndHResult()
    {
        Assert.Equal("SnapWindowWithZOrder: 0x80010108: x", Errors.Format("SnapWindowWithZOrder", unchecked((int)0x80010108), "x"));
    }

    [Fact]
    public void LastErrorIsPerThread()
    {
        Assert.Equal(-1, Errors.Fail(-1, "s", 5, "d"));
        Assert.Equal(5, Errors.Last(out _));
        int other = -99;
        var t = new Thread(() => other = Errors.Last(out _));
        t.Start();
        t.Join();
        Assert.Equal(0, other);
        Errors.Clear();
    }

    [Fact]
    public unsafe void CopyWideCutsAndTerminates()
    {
        char* buf = stackalloc char[4];
        Assert.Equal(7u, Errors.CopyWide("abcdef", buf, 4));
        Assert.Equal("abc", new string(buf));
        Assert.Equal(4u, Errors.CopyWide("abc", null, 0));
    }

    [Fact]
    public void BadArgsAreRejectedWithoutTheShell()
    {
        Assert.Equal(Snap.BadArg, Snap.SnapHalf(IntPtr.Zero, 2, 0));
        Assert.Equal(Snap.BadArg, Snap.IsSnapped(IntPtr.Zero));
        Assert.Equal(Snap.BadArg, Snap.Unsnap(IntPtr.Zero));
        Assert.Equal(Snap.BadArg, Snap.PlaceFallback(IntPtr.Zero, new WsRect(0, 0, 1, 1)));
        Snap.LastError(out string text);
        Assert.StartsWith("ws_place_fallback: 0x80070578", text);
    }

    [Fact]
    public void NoComMeansNotSta()
    {
        int r = 0;
        var t = new Thread(() => r = Snap.Init());
        t.Start();
        t.Join();
        Assert.Equal(Snap.NotSta, r);
    }

    [Fact]
    public void MtaIsNotSta()
    {
        int r = 0;
        var t = new Thread(() => r = Snap.Init());
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        t.Join();
        Assert.Equal(Snap.NotSta, r);
    }

    [Fact]
    public void GuidsAreTheKnownOnes()
    {
        Assert.Equal("1da3501e-cf8d-5263-a3c5-7f0e104a514a", Shell.SnapComponentIids[0].Iid.ToString());
        Assert.Equal(TypeLib.SnapServiceProviderIid, Shell.IidSnapServiceProvider.ToString("B"));
        Assert.Equal(16, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Shell.WinRtRect)));
    }

    [Fact]
    public void OuterKeepsInvisibleBorders()
    {
        var outer = new WsRect(93, 100, 1107, 807);
        var frame = new WsRect(100, 100, 1100, 800);
        Assert.Equal(new WsRect(-7, 0, 967, 1047), WindowOps.OuterForVisible(new WsRect(0, 0, 960, 1040), outer, frame));
    }

    [Fact]
    public void HalvesSplitTheWorkArea()
    {
        var work = new WsRect(0, 0, 1921, 1040);
        Assert.Equal(new WsRect(0, 0, 960, 1040), WindowOps.HalfOf(work, 0));
        Assert.Equal(new WsRect(960, 0, 1921, 1040), WindowOps.HalfOf(work, 1));
    }

    [Fact]
    public void NormalPositionIsWorkspaceRelative()
    {
        var monitor = new WsRect(0, 0, 1920, 1080);
        var work = new WsRect(0, 40, 1920, 1080);
        Assert.Equal(new WsRect(10, 10, 500, 560), WindowOps.NormalPositionFor(new WsRect(10, 50, 500, 600), monitor, work, false));
        Assert.Equal(new WsRect(10, 50, 500, 600), WindowOps.NormalPositionFor(new WsRect(10, 50, 500, 600), monitor, work, true));
    }

    [Fact]
    public void ImageCarriesBothTypeLibraries()
    {
        string dll = TypeLib.ModulePath();
        Assert.NotNull(dll);
        Assert.EndsWith("WinSnap.dll", dll, StringComparison.OrdinalIgnoreCase);
        // TYPELIB 1 (32-bit) and 2 (64-bit) from tlb/winsnap.res
        Assert.True(HasRes(dll, 1));
        Assert.True(HasRes(dll, 2));
    }

    private static unsafe bool HasRes(string path, int id)
    {
        IntPtr m;
        fixed (char* p = path) m = Native.LoadLibraryExW(p, IntPtr.Zero, Native.LOAD_LIBRARY_AS_DATAFILE);
        try { fixed (char* t = "TYPELIB") return Native.FindResourceW(m, (IntPtr)id, t) != IntPtr.Zero; }
        finally { Native.FreeLibrary(m); }
    }
}

using System.Runtime.InteropServices;

namespace EasyClipboard;

// One DPI rule for every window in the app (PerMonitorV2):
// - Forms use AutoScaleMode.Dpi but never set AutoScaleDimensions, so WinForms does no startup auto-scaling.
// - Code scales each logical (96 DPI) number exactly once: with these helpers while building controls, or with
//   LogicalToDeviceUnits on a live control.
// - When a window moves to a monitor with another DPI, WinForms rescales its controls by newDpi / oldDpi, and the
//   window redraws its DPI-baked bitmaps (MainWindow.OnDpiChanged).
internal static class UiScale
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    // The DPI WinForms gives a control before its window exists, so Px(n) == control.LogicalToDeviceUnits(n)
    // for any control that has no handle yet.
    internal static int Dpi { get; } = SystemDpi();

    internal static int Px(int logical) => (int)Math.Round(logical * (double)Dpi / 96);
    internal static Size Px(int width, int height) => new(Px(width), Px(height));
    internal static Padding Pad(int all) => new(Px(all));
    internal static Padding Pad(int left, int top, int right, int bottom) => new(Px(left), Px(top), Px(right), Px(bottom));

    private static int SystemDpi()
    {
        try { return GetDpiForSystem() is var dpi and > 0 ? (int)dpi : 96; }
        catch (EntryPointNotFoundException) { return 96; }
    }
}

using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Sinkhole.App.Shell;

/// <summary>The ordinary Windows title bar, in the app's colours. Windows 10 can only make it dark, not navy.</summary>
internal static class TitleBar
{
    public static void Paint(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        Set(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
        Set(handle, Native.DWMWA_CAPTION_COLOR, Color(window, "Bg"));
        Set(handle, Native.DWMWA_BORDER_COLOR, Color(window, "Line"));
        Set(handle, Native.DWMWA_TEXT_COLOR, Color(window, "Text"));
    }

    /// <summary>A window pinned to the desktop can't be minimized or maximized, so it shouldn't offer to be.</summary>
    public static void OfferSizing(Window window, bool offer)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        const nint buttons = Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX;
        var style = Native.GetWindowLongPtr(handle, Native.GWL_STYLE);
        Native.SetWindowLongPtr(handle, Native.GWL_STYLE, offer ? style | buttons : style & ~buttons);
        Native.SetWindowPos(handle, 0, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
    }

    private static int Color(Window window, string key)
    {
        var c = ((SolidColorBrush)window.FindResource(key)).Color;
        return c.R | c.G << 8 | c.B << 16;
    }

    private static void Set(nint handle, int attribute, int value) => _ = Native.DwmSetWindowAttribute(handle, attribute, value, sizeof(int));
}

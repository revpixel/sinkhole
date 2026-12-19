using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static Sinkhole.App.Shell.Native;

namespace Sinkhole.App.Shell;

/// <summary>
/// Keeps a window on the desktop, behind every other window. The desktop (Explorer's "Progman" window) is made its
/// owner, and Windows always keeps a window in front of its owner, so it also stays visible through Show Desktop.
/// </summary>
internal sealed class DesktopPin
{
    private static readonly uint ExplorerRestarted = RegisterWindowMessage("TaskbarCreated");
    private readonly Window _window;
    private readonly nint _handle;
    private bool _pinned;
    private bool _peeking;

    public DesktopPin(Window window)
    {
        _window = window;
        _handle = new WindowInteropHelper(window).EnsureHandle();
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);
        window.Deactivated += (_, _) => EndPeek();
    }

    public bool Pinned
    {
        get => _pinned;
        set
        {
            _pinned = value;
            _peeking = false;
            Adopt();
            if (value) Sink();
        }
    }

    /// <summary>Brings the window to the front. A pinned one goes back down when another window is used.</summary>
    public void Peek()
    {
        _peeking = _pinned;
        if (_window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(_window); // maximized again, if it was
        _window.Show();
        SetWindowPos(_handle, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        _window.Activate();
    }

    private void EndPeek()
    {
        if (!_peeking) return;
        _peeking = false;
        Sink();
    }

    private void Adopt() => SetWindowLongPtr(_handle, GWLP_HWNDPARENT, _pinned ? FindWindow("Progman", null) : 0);

    private void Sink() => SetWindowPos(_handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_WINDOWPOSCHANGING && _pinned && !_peeking)
        {
            // Clicking the widget would raise it. Turn every change of depth into "to the back".
            var position = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((position.flags & SWP_NOZORDER) == 0)
            {
                position.hwndInsertAfter = HWND_BOTTOM;
                Marshal.StructureToPtr(position, lParam, false);
            }
        }
        else if ((uint)message == ExplorerRestarted && _pinned)
        {
            Adopt();
            Sink();
        }
        return 0;
    }
}

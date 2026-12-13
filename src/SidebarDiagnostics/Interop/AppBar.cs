using System.Runtime.InteropServices;
using static SidebarDiagnostics.Interop.NativeMethods;

namespace SidebarDiagnostics.Interop;

/// <summary>
/// Registers a window as a Windows "application desktop toolbar" so that the shell
/// reserves screen space for it (maximized windows no longer overlap the sidebar).
/// </summary>
internal sealed class AppBar : IDisposable
{
    private readonly IntPtr _hwnd;
    private bool _registered;

    public AppBar(IntPtr hwnd)
    {
        _hwnd = hwnd;
        CallbackMessage = RegisterWindowMessage("SidebarDiagnostics.AppBarMessage");
    }

    public uint CallbackMessage { get; }

    public bool IsRegistered => _registered;

    public void Register()
    {
        if (_registered)
        {
            return;
        }

        var data = CreateData();
        data.uCallbackMessage = CallbackMessage;
        _registered = SHAppBarMessage(ABM_NEW, ref data) != UIntPtr.Zero;
    }

    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        var data = CreateData();
        SHAppBarMessage(ABM_REMOVE, ref data);
        _registered = false;
    }

    /// <summary>
    /// Negotiates a position with the shell and returns the rectangle (physical pixels)
    /// the window should occupy.
    /// </summary>
    public RECT SetPosition(bool rightEdge, RECT proposed, int width)
    {
        var data = CreateData();
        data.uEdge = rightEdge ? ABE_RIGHT : ABE_LEFT;
        data.rc = proposed;
        ApplyWidth(ref data.rc, rightEdge, width);

        SHAppBarMessage(ABM_QUERYPOS, ref data);

        // The shell may have moved the edge (e.g. vertical taskbar on the same side).
        ApplyWidth(ref data.rc, rightEdge, width);

        SHAppBarMessage(ABM_SETPOS, ref data);
        return data.rc;
    }

    public void NotifyActivated()
    {
        if (_registered)
        {
            var data = CreateData();
            SHAppBarMessage(ABM_ACTIVATE, ref data);
        }
    }

    public void NotifyWindowPosChanged()
    {
        if (_registered)
        {
            var data = CreateData();
            SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref data);
        }
    }

    /// <summary>Marks the bar as unregistered without telling the shell (after an Explorer restart).</summary>
    public void Forget() => _registered = false;

    public void Dispose() => Unregister();

    private static void ApplyWidth(ref RECT rc, bool rightEdge, int width)
    {
        if (rightEdge)
        {
            rc.Left = rc.Right - width;
        }
        else
        {
            rc.Right = rc.Left + width;
        }
    }

    private APPBARDATA CreateData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
        hWnd = _hwnd,
    };
}

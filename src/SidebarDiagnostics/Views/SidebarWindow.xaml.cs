using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SidebarDiagnostics.Interop;
using SidebarDiagnostics.Models;
using SidebarDiagnostics.ViewModels;
using static SidebarDiagnostics.Interop.NativeMethods;
using Screen = System.Windows.Forms.Screen;

namespace SidebarDiagnostics.Views;

public partial class SidebarWindow : Window
{
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

    private AppSettings _settings;
    private IntPtr _hwnd;
    private AppBar? _appBar;
    private bool _layoutPending;
    private bool _inLayout;
    private bool _fullscreenAppActive;
    private bool _userHidden;

    public SidebarWindow(SidebarViewModel viewModel, AppSettings settings)
    {
        _settings = settings;
        DataContext = viewModel;
        InitializeComponent();
        MouseRightButtonUp += OnRightClick;
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        SetExStyle(_hwnd, WS_EX_TRANSPARENT, settings.ClickThrough);
        ApplyZOrder();
        UpdatePosition();
    }

    /// <summary>Hides the sidebar and gives the reserved screen space back (or restores both).</summary>
    public void SetSidebarVisible(bool visible)
    {
        _userHidden = !visible;
        if (visible)
        {
            Show();
            UpdatePosition();
        }
        else
        {
            _appBar?.Unregister();
            Hide();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

        // Not in Alt+Tab, never steals focus.
        SetExStyle(_hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, true);
        SetExStyle(_hwnd, WS_EX_APPWINDOW, false);

        _appBar = new AppBar(_hwnd);
        ApplySettings(_settings);
    }

    protected override void OnClosed(EventArgs e)
    {
        _appBar?.Dispose();
        base.OnClosed(e);
    }

    private void ApplyZOrder() => Topmost = _settings.AlwaysOnTop && !_fullscreenAppActive;

    private void ScheduleLayout()
    {
        if (_layoutPending)
        {
            return;
        }

        _layoutPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _layoutPending = false;
            UpdatePosition();
        });
    }

    private void UpdatePosition()
    {
        if (_hwnd == IntPtr.Zero || _appBar is null || _inLayout || _userHidden)
        {
            return;
        }

        _inLayout = true;
        try
        {
            var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _settings.MonitorDeviceName)
                         ?? Screen.PrimaryScreen
                         ?? Screen.AllScreens[0];

            var bounds = screen.Bounds;
            var work = screen.WorkingArea;
            int width = (int)Math.Round(_settings.Width * GetMonitorScale(bounds));
            bool right = _settings.Edge == DockEdge.Right;

            RECT rect;
            if (_settings.ReserveScreenSpace)
            {
                _appBar.Register();
                rect = _appBar.SetPosition(right, new RECT(bounds.Left, work.Top, bounds.Right, work.Bottom), width);
            }
            else
            {
                _appBar.Unregister();
                rect = right
                    ? new RECT(work.Right - width, work.Top, work.Right, work.Bottom)
                    : new RECT(work.Left, work.Top, work.Left + width, work.Bottom);
            }

            SetWindowPos(_hwnd, IntPtr.Zero, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
        finally
        {
            _inLayout = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_appBar is not null && msg == (int)_appBar.CallbackMessage)
        {
            switch (wParam.ToInt32())
            {
                case ABN_POSCHANGED:
                    ScheduleLayout();
                    break;
                case ABN_FULLSCREENAPP:
                    _fullscreenAppActive = lParam != IntPtr.Zero;
                    ApplyZOrder();
                    break;
            }

            handled = true;
            return IntPtr.Zero;
        }

        if (msg == (int)TaskbarCreatedMessage)
        {
            // Explorer restarted: our AppBar registration is gone.
            _appBar?.Forget();
            ScheduleLayout();
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case WM_ACTIVATE:
                _appBar?.NotifyActivated();
                break;
            case WM_WINDOWPOSCHANGED:
                _appBar?.NotifyWindowPosChanged();
                break;
            case WM_DISPLAYCHANGE:
            case WM_DPICHANGED:
                ScheduleLayout();
                break;
            case WM_SETTINGCHANGE when wParam.ToInt32() == SPI_SETWORKAREA && !_settings.ReserveScreenSpace:
                ScheduleLayout();
                break;
        }

        return IntPtr.Zero;
    }

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        ((App)Application.Current).ShowMenuAtCursor();
        e.Handled = true;
    }
}

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PCWattWidget;

public static class TaskbarDockHelper
{
    private const int GwlpHwndParent = -8;
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private static readonly IntPtr HwndTopMost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    private enum UserNotificationState
    {
        NotPresent = 1,
        Busy = 2,
        RunningD3dFullScreen = 3,
        PresentationMode = 4,
        AcceptsNotifications = 5,
        QuietTime = 6,
        App = 7
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hWndParent, IntPtr hWndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern IntPtr SetWindowLongPtr32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out UserNotificationState pquns);

    private static IntPtr _attachedTaskbarHwnd = IntPtr.Zero;

    private static void SetWindowOwner(IntPtr hwnd, IntPtr ownerHwnd)
    {
        if (IntPtr.Size == 8)
            SetWindowLongPtr64(hwnd, GwlpHwndParent, ownerHwnd);
        else
            SetWindowLongPtr32(hwnd, GwlpHwndParent, ownerHwnd);
    }

    public static void ApplyToolWindowStyle(Window window, bool noActivate)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int exStyle = GetWindowLong32(hwnd, GwlExStyle) | WsExToolWindow;
        if (noActivate)
            exStyle |= WsExNoActivate;
        else
            exStyle &= ~WsExNoActivate;

        SetWindowLong32(hwnd, GwlExStyle, exStyle);
    }

    public static void AttachToTaskbarOwner(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar != IntPtr.Zero && taskbar != _attachedTaskbarHwnd)
        {
            SetWindowOwner(hwnd, taskbar);
            _attachedTaskbarHwnd = taskbar;
        }
    }

    public static void DetachFromTaskbarOwner(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (_attachedTaskbarHwnd != IntPtr.Zero)
        {
            SetWindowOwner(hwnd, IntPtr.Zero);
            _attachedTaskbarHwnd = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
    }

    private const uint MonitorDefaultToNearest = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static bool IsFullscreenAppActive()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);

            if (SHQueryUserNotificationState(out var state) == 0)
            {
                if (state == UserNotificationState.RunningD3dFullScreen ||
                    state == UserNotificationState.PresentationMode)
                {
                    return true;
                }
                if (state == UserNotificationState.Busy)
                {
                    // On multi-monitor setups, only hide primary taskbar widget if the busy fullscreen window is on the primary taskbar's monitor
                    if (fg == IntPtr.Zero || taskbar == IntPtr.Zero) return true;
                    IntPtr busyFgMon = MonitorFromWindow(fg, MonitorDefaultToNearest);
                    IntPtr busyTbMon = MonitorFromWindow(taskbar, MonitorDefaultToNearest);
                    if (busyFgMon == busyTbMon) return true;
                }
            }

            if (fg == IntPtr.Zero) return false;

            // Ignore our own windows
            GetWindowThreadProcessId(fg, out uint fgPid);
            if (fgPid == (uint)Environment.ProcessId) return false;

            var cls = new System.Text.StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "Windows.UI.Core.CoreWindow")
            {
                return false;
            }

            if (taskbar == IntPtr.Zero) return false;

            if (GetWindowRect(fg, out var fgRect) && GetWindowRect(taskbar, out var tbRect))
            {
                IntPtr fgMon = MonitorFromWindow(fg, MonitorDefaultToNearest);
                IntPtr tbMon = MonitorFromWindow(taskbar, MonitorDefaultToNearest);

                // Only hide if the fullscreen window is on the same monitor as the primary taskbar
                if (fgMon == tbMon && fgMon != IntPtr.Zero)
                {
                    var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
                    if (GetMonitorInfo(fgMon, ref mi))
                    {
                        if (fgRect.Left <= mi.rcMonitor.Left + 2 &&
                            fgRect.Top <= mi.rcMonitor.Top + 2 &&
                            fgRect.Right >= mi.rcMonitor.Right - 2 &&
                            fgRect.Bottom >= mi.rcMonitor.Bottom - 2)
                        {
                            return true;
                        }
                    }
                }
            }
        }
        catch
        {
            // Ignore if unavailable
        }
        return false;
    }

    public static bool TryGetTaskbarDockRect(out Rect taskbarRect, out Rect trayRect)
    {
        taskbarRect = default;
        trayRect = default;

        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar))
        {
            return false;
        }

        if (!GetWindowRect(taskbar, out taskbarRect) || taskbarRect.Height < 20)
        {
            return false;
        }

        IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && GetWindowRect(tray, out trayRect) && trayRect.Width > 0)
        {
            return true;
        }

        trayRect = new Rect
        {
            Left = taskbarRect.Right - 180,
            Top = taskbarRect.Top,
            Right = taskbarRect.Right,
            Bottom = taskbarRect.Bottom
        };
        return true;
    }

    public static void DockToTaskbar(Window window)
    {
        AttachToTaskbarOwner(window);

        if (!TryGetTaskbarDockRect(out var taskbarRect, out var trayRect))
        {
            return;
        }

        var source = PresentationSource.FromVisual(window);
        if (source?.CompositionTarget == null)
        {
            return;
        }

        Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
        double dipTaskbarTop = taskbarRect.Top * fromDevice.M22;
        double dipTaskbarHeight = taskbarRect.Height * fromDevice.M22;
        double dipTrayLeft = trayRect.Left * fromDevice.M11;

        window.UpdateLayout();
        double width = window.ActualWidth;
        double height = window.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double targetLeft = dipTrayLeft - width - 6;
        double targetTop = dipTaskbarTop + (dipTaskbarHeight - height) / 2.0;

        if (Math.Abs(window.Left - targetLeft) > 0.5)
        {
            window.Left = targetLeft;
        }
        if (Math.Abs(window.Top - targetTop) > 0.5)
        {
            window.Top = targetTop;
        }
    }

    public static void EnsureTopMost(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    /// <summary>
    /// Returns the monitor work area in WPF DIPs for whichever display currently contains the given window.
    /// Falls back to SystemParameters.WorkArea if the window handle or DPI transform is unavailable.
    /// </summary>
    public static System.Windows.Rect GetMonitorWorkAreaDip(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            var source = PresentationSource.FromVisual(window);
            if (hwnd != IntPtr.Zero && source?.CompositionTarget != null)
            {
                var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
                var wa = screen.WorkingArea;
                Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
                return new System.Windows.Rect(
                    wa.Left * fromDevice.M11,
                    wa.Top * fromDevice.M22,
                    wa.Width * fromDevice.M11,
                    wa.Height * fromDevice.M22);
            }
        }
        catch { }

        return SystemParameters.WorkArea;
    }
}

using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ShufflerPilotControl.Services;

internal sealed class EmulatorHost : HwndHost
{
    private const int WindowStyle = -16;
    private const int ChildStyle = 0x40000000;
    private const int ContainerStyle = ChildStyle | 0x10000000 | 0x04000000 | 0x02000000;
    private const int TopLevelStyle = unchecked((int)0x80CF0000); // Popup and overlapped window decorations
    private const int ResizeFlags = 0x0004 | 0x0010 | 0x0020; // Keep stacking order and focus, apply frame changes
    private const uint LocationChange = 0x800B;

    private IntPtr _container;
    private IntPtr _emulator;
    private IntPtr _locationHook;
    private WinEventCallback? _locationCallback;
    private bool _resizeQueued;

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        _container = CreateWindowEx(0, "STATIC", "", ContainerStyle,
            0, 0, 0, 0, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_container == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception();
        return new HandleRef(this, _container);
    }

    public bool Attach(IntPtr window)
    {
        if (_container == IntPtr.Zero || window == IntPtr.Zero) return false;
        if (_emulator == window && GetParent(window) == _container)
        {
            ResizeEmulator();
            return true;
        }

        // BizHawk keeps its own rendering surface, controller menus and input handling.
        int style = GetWindowLong(window, WindowStyle);
        SetWindowLong(window, WindowStyle, (style & ~TopLevelStyle) | ChildStyle);
        SetParent(window, _container);
        if (GetParent(window) != _container)
        {
            SetWindowLong(window, WindowStyle, style);
            return false;
        }

        _emulator = window;
        WatchEmulatorBounds(window);
        ResizeEmulator();
        return true;
    }

    protected override void OnWindowPositionChanged(System.Windows.Rect bounds)
    {
        base.OnWindowPositionChanged(bounds);
        ResizeEmulator();
    }

    private void ResizeEmulator()
    {
        if (_emulator == IntPtr.Zero || GetParent(_emulator) != _container) return;
        if (GetWindowRect(_container, out var target) && GetWindowRect(_emulator, out var actual)
            && (target.Left != actual.Left || target.Top != actual.Top ||
                target.Right != actual.Right || target.Bottom != actual.Bottom))
            SetWindowPos(_emulator, IntPtr.Zero, 0, 0, target.Right - target.Left, target.Bottom - target.Top, ResizeFlags);
    }

    private void WatchEmulatorBounds(IntPtr window)
    {
        StopWatchingBounds();
        GetWindowThreadProcessId(window, out uint processId);
        if (processId == 0) return;
        _locationCallback = OnEmulatorLocationChanged;
        _locationHook = SetWinEventHook(LocationChange, LocationChange, IntPtr.Zero,
            _locationCallback, processId, 0, 0); // WINEVENT_OUTOFCONTEXT
    }

    private void OnEmulatorLocationChanged(IntPtr hook, uint eventId, IntPtr window,
        int objectId, int childId, uint eventThread, uint eventTime)
    {
        if (hook != _locationHook || window != _emulator || objectId != 0 || childId != 0 || _resizeQueued) return;
        _resizeQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() =>
        {
            _resizeQueued = false;
            ResizeEmulator();
        }));
    }

    private void StopWatchingBounds()
    {
        if (_locationHook != IntPtr.Zero) UnhookWinEvent(_locationHook);
        _locationHook = IntPtr.Zero;
        _locationCallback = null;
    }

    protected override void DestroyWindowCore(HandleRef window)
    {
        StopWatchingBounds();
        DestroyWindow(window.Handle);
        _container = IntPtr.Zero;
        _emulator = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr window, IntPtr parent);
    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);

    private delegate void WinEventCallback(IntPtr hook, uint eventId, IntPtr window, int objectId,
        int childId, uint eventThread, uint eventTime);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
        WinEventCallback callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
}

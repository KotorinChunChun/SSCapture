using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace SSCapture.Capture;

internal static class CaptureNative
{
    internal const int WsExToolWindow = 0x00000080;
    internal const int WmDisplayChange = 0x007e;
    internal const int WmDpiChanged = 0x02e0;
    internal const int WmSessionChange = 0x02b1;
    internal const int WmActivateApp = 0x001c;
    internal const int WmSysCommand = 0x0112;
    internal const int ScKeyMenu = 0xf100;
    private delegate bool MonitorCallback(nint monitor, nint dc, ref NativeRect bounds, nint data);
    private delegate bool WindowCallback(nint window, nint data);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalCursorPos(out NativePoint point);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetPhysicalCursorPos(int x, int y);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLayeredWindowAttributes(nint window, out uint color, out byte alpha, out uint flags);
    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect bounds);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out NativeRect bounds);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int MapWindowPoints(nint from, nint to, ref NativeRect bounds, uint pointCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder text, int count);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRect value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeInt(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);
    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    internal const uint ExcludeFromCapture = 0x11;
    internal static void RaiseWithoutActivation(nint window) => _ = SetWindowPos(window, -1, 0, 0, 0, 0, 0x0013);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSUnRegisterSessionNotification(nint window);

    internal static Point CursorPosition()
    {
        if (!TryCursorPosition(out Point point)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return point;
    }

    internal static bool TryCursorPosition(out Point point)
    {
        bool available = GetPhysicalCursorPos(out NativePoint native);
        point = new Point(native.X, native.Y);
        return available;
    }

    internal static Keys Modifiers(bool queuedKeyState = false)
    {
        bool Down(int key) => ((queuedKeyState ? GetKeyState(key) : GetAsyncKeyState(key)) & 0x8000) != 0;
        return (Down(0x10) ? Keys.Shift : Keys.None) | (Down(0x11) ? Keys.Control : Keys.None) | (Down(0x12) ? Keys.Alt : Keys.None);
    }

    internal static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static bool IsModifierTransition(int message, nint key) =>
        (message is 0x0100 or 0x0101 or 0x0104 or 0x0105) && (key.ToInt32() is 0x10 or 0x11 or 0x12 or >= 0xa0 and <= 0xa5);

    internal static bool IsAltTransition(int message, nint key) =>
        (message is 0x0100 or 0x0101 or 0x0104 or 0x0105) && (key.ToInt32() is 0x12 or 0xa4 or 0xa5);

    internal static Size DragThreshold(int dpi) => new(
        Math.Max(2, GetSystemMetricsForDpi(68 /* SM_CXDRAG */, (uint)Math.Max(96, dpi))),
        Math.Max(2, GetSystemMetricsForDpi(69 /* SM_CYDRAG */, (uint)Math.Max(96, dpi))));

    internal static DesktopSnapshot TakeAfterOverlaysClosed(bool includeCursor = false)
    {
        // Drain compositor work after hiding/disposing our HWNDs before reading current pixels.
        SynchronizeDesktop();
        return DesktopSnapshot.Take(includeCursor);
    }

    internal static void DisableTransitions(Form form)
    {
        int disabled = 1;
        int result = DwmSetWindowAttribute(form.Handle, 3 /* DWMWA_TRANSITIONS_FORCEDISABLED */, ref disabled, sizeof(int));
        if (result < 0) throw new IOException("撮影前の画面アニメーションを抑止できません。", Marshal.GetExceptionForHR(result));
    }

    internal static void SynchronizeDesktop()
    {
        int result = DwmFlush();
        if (result < 0) throw new IOException("撮影前の画面描画を同期できません。", Marshal.GetExceptionForHR(result));
    }

    internal static bool OwnsForegroundWindow()
    {
        nint foreground = GetForegroundWindow();
        if (foreground == 0) return false;
        GetWindowThreadProcessId(foreground, out uint processId);
        return processId == Environment.ProcessId;
    }

    internal static bool ForegroundTransition => GetForegroundWindow() == 0;

    internal static IReadOnlyList<Rectangle> MonitorBounds()
    {
        List<Rectangle> monitors = [];
        MonitorCallback callback = (nint monitor, nint dc, ref NativeRect bounds, nint data) =>
        {
            Rectangle rectangle = bounds.ToRectangle();
            if (rectangle.Width > 0 && rectangle.Height > 0) monitors.Add(rectangle);
            return true;
        };
        if (!EnumDisplayMonitors(0, 0, callback, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (monitors.Count == 0) throw new InvalidOperationException("撮影可能なディスプレイがありません。");
        return monitors;
    }

    internal static IReadOnlyList<CaptureWindow> CaptureWindows(Rectangle desktop, bool includeClientBounds = false)
        => EnumerateCaptureWindows(desktop, includeClientBounds);

    internal static IReadOnlyList<CaptureWindow> EnumerateCaptureWindows() => EnumerateCaptureWindows(null, false);

    internal static IReadOnlyList<FrozenWindow>? ReadFrozenWindows(Rectangle desktop, bool includeControls = true)
    {
        List<FrozenWindow> result = [];
        bool complete = true;
        EnumerateCaptureWindows(desktop, includeClientBounds: true, frozen: result, includeControls: includeControls, markIncomplete: () => complete = false);
        return complete ? result : null;
    }

    private static IReadOnlyList<CaptureWindow> EnumerateCaptureWindows(Rectangle? desktop, bool includeClientBounds,
        List<FrozenWindow>? frozen = null, bool includeControls = false, Action? markIncomplete = null)
    {
        List<CaptureWindow> windows = [];
        nint shell = GetShellWindow();
        var title = new StringBuilder(512);
        var className = new StringBuilder(256);
        bool completed = EnumWindows((window, data) =>
        {
            if (window == shell || !IsWindowVisible(window) || IsIconic(window)) return true;
            uint thread = GetWindowThreadProcessId(window, out uint process);
            if (thread == 0 || process == 0)
            {
                if (IsWindowVisible(window) && !IsIconic(window)) markIncomplete?.Invoke();
                return true;
            }
            long style = GetWindowLongPtr(window, -20 /* GWL_EXSTYLE */).ToInt64();
            bool inputTransparent = (style & 0x20 /* WS_EX_TRANSPARENT */) != 0;
            bool layered = (style & 0x80000 /* WS_EX_LAYERED */) != 0;
            if (inputTransparent && frozen is null) return true;
            if (layered && GetLayeredWindowAttributes(window, out _, out byte alpha, out uint flags)
                && (flags & 2 /* LWA_ALPHA */) != 0 && alpha == 0) return true;
            if (DwmGetWindowAttributeInt(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (DwmGetWindowAttribute(window, 9, out NativeRect bounds, Marshal.SizeOf<NativeRect>()) != 0
                && !GetWindowRect(window, out bounds))
            {
                if (IsWindowVisible(window) && !IsIconic(window)) markIncomplete?.Invoke();
                return true;
            }
            Rectangle clipped = desktop is Rectangle area ? CaptureGeometry.Clip(bounds.ToRectangle(), area) : bounds.ToRectangle();
            bool selectable = !inputTransparent && (desktop.HasValue ? CaptureGeometry.IsUsable(clipped) : clipped.Width > 0 && clipped.Height > 0);
            if (selectable || frozen is not null && clipped.Width > 0 && clipped.Height > 0)
            {
                title.Clear();
                className.Clear();
                if (!desktop.HasValue) title.EnsureCapacity(GetWindowTextLength(window) + 2);
                GetWindowText(window, title, title.Capacity);
                GetClassName(window, className, className.Capacity);
                string caption = title.ToString();
                if (desktop.HasValue) caption = caption.Replace('\r', ' ').Replace('\n', ' ').Trim();
                var target = new CaptureWindow(clipped, caption, window, process, thread,
                    GetWindow(window, 4 /* GW_OWNER */), frozen?.Count ?? windows.Count, className.ToString())
                    { ClientBoundsAtSelection = includeClientBounds && selectable ? ReadClientBounds(window) : null };
                if (GetWindowThreadProcessId(window, out uint currentProcess) == thread && currentProcess == process)
                {
                    if (selectable) windows.Add(target);
                    frozen?.Add(new(target, bounds.ToRectangle(), selectable, layered,
                        includeControls && selectable && !layered && !FrozenCaptureTargets.IsBrowser(target) && target.ClientBoundsAtSelection is Rectangle client
                            ? ReadFrozenControls(window, client) : null));
                }
                else if (IsWindowVisible(window) && !IsIconic(window)) markIncomplete?.Invoke();
            }
            return true;
        }, 0);
        if (!completed) markIncomplete?.Invoke();
        return windows;
    }

    // Native child geometry is inexpensive enough to sample on both sides of the desktop copy.
    // UI Automation providers can respond later with unrelated layout, so frozen selection never queries them.
    private static IReadOnlyList<FrozenControl>? ReadFrozenControls(nint window, Rectangle client)
    {
        List<FrozenControl> controls = [];
        int remaining = 256;
        return ReadChildren(window, client, depth: 0) ? controls : null;

        bool ReadChildren(nint parent, Rectangle viewport, int depth)
        {
            List<Rectangle> foreground = [];
            for (nint child = GetWindow(parent, 5 /* GW_CHILD */); child != 0; child = GetWindow(child, 2 /* GW_HWNDNEXT */))
            {
                if (remaining-- == 0 || depth == 24) return false;
                if (!IsWindowVisible(child)) continue;
                if (!GetWindowRect(child, out var native)) return false;
                Rectangle bounds = native.ToRectangle();
                Rectangle visible = Rectangle.Intersect(bounds, viewport);
                if (visible.Width <= 0 || visible.Height <= 0) continue;
                long style = GetWindowLongPtr(child, -20 /* GWL_EXSTYLE */).ToInt64();
                if (foreground.Any(rectangle => rectangle.IntersectsWith(visible))) return false;
                foreground.Add(visible);
                if ((style & (0x20 /* WS_EX_TRANSPARENT */ | 0x80000 /* WS_EX_LAYERED */)) != 0) return false;
                if (ReadClientBounds(child) is Rectangle childClient && !ReadChildren(child, Rectangle.Intersect(visible, childClient), depth + 1))
                    return false;
                if (bounds == visible && bounds != viewport) controls.Add(new(child, bounds));
            }
            return true;
        }
    }

    internal static IReadOnlyList<Rectangle> WindowBounds(Rectangle desktop) =>
        CaptureWindows(desktop).Select(window => window.Bounds).ToArray();

    internal static Rectangle RequireCaptureWindow(CaptureWindow target)
    {
        RequireWindowIdentity(target);
        if (DwmGetWindowAttribute(target.Handle, 9, out NativeRect bounds, Marshal.SizeOf<NativeRect>()) != 0
            && !GetWindowRect(target.Handle, out bounds))
            throw new InvalidOperationException("選択したウィンドウの範囲を取得できません。");
        return bounds.ToRectangle();
    }

    internal static void RequireWindowIdentity(CaptureWindow target)
    {
        if (!MatchesWindowIdentity(target))
            throw new InvalidOperationException("選択したウィンドウは利用できなくなりました。選び直してください。");
        if (!IsWindowVisible(target.Handle) || IsIconic(target.Handle))
            throw new InvalidOperationException("選択したウィンドウが非表示か最小化されています。表示してから撮影してください。");
    }

    internal static bool MatchesWindowIdentity(CaptureWindow target)
    {
        uint thread = GetWindowThreadProcessId(target.Handle, out uint process);
        return thread != 0 && thread == target.ThreadId && process == target.ProcessId;
    }

    internal static Rectangle RequireClientBounds(CaptureWindow target)
    {
        RequireWindowIdentity(target);
        Rectangle? bounds = ReadClientBounds(target.Handle);
        RequireWindowIdentity(target);
        return bounds ?? throw new InvalidOperationException("選択したウィンドウの描画領域を取得できません。");
    }

    private static Rectangle? ReadClientBounds(nint window)
    {
        // The capture thread is PerMonitorV2. Passing both corners also handles mirrored windows.
        if (!GetClientRect(window, out NativeRect bounds) || bounds.Right <= 0 || bounds.Bottom <= 0)
            return null;
        if (MapWindowPoints(window, 0, ref bounds, 2) == 0 && Marshal.GetLastPInvokeError() != 0)
            return null;
        Rectangle mapped = bounds.ToRectangle();
        return mapped.Width > 0 && mapped.Height > 0 ? mapped : null;
    }
}

internal sealed record CaptureWindow(Rectangle Bounds, string Title, nint Handle, uint ProcessId, uint ThreadId,
    nint Owner = 0, int ZOrder = 0, string ClassName = "")
{
    internal Rectangle? ClientBoundsAtSelection { get; init; }
}

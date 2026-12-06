using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SSCapture.Services;

internal sealed record WebPasteFocus(long Window, long Focus, string DocumentUrl, bool DocumentFocused,
    string? ControlName, string? ControlId, string RuntimeId);

internal static class WebPaste
{
    internal static async Task<bool> TryPasteAsync(ExternalApplication app, uint sequence, long previousWindow,
        Func<bool>? stillActive = null)
    {
        using var worker = new CaptureContextClient();
        return await TryPasteAsync(app, sequence, previousWindow, worker.ObserveWebPasteFocusAsync,
            WebPasteInput.ReadForeground, WebPasteInput.IsBrowser, WebPasteInput.ReadAppId,
            WebPasteInput.ClipboardSequence, WebPasteInput.Paste, stillActive, TimeSpan.FromSeconds(5));
    }

    internal static async Task<bool> TryPasteAsync(ExternalApplication app, uint sequence, long previousWindow,
        Func<Task<WebPasteFocus?>> observe, Func<(long Window, long Focus)?> foreground, Func<long, bool> isBrowser,
        Func<long, string?> readAppId, Func<uint> clipboard, Func<long, long, uint, bool> paste, Func<bool>? stillActive,
        TimeSpan timeout)
    {
        var expectedUrl = app.GetWebUri();
        var watch = Stopwatch.StartNew();
        WebPasteFocus? previous = null;
        while (watch.Elapsed < timeout)
        {
            if (sequence == 0 || clipboard() != sequence || stillActive?.Invoke() == false) return false;
            var native = foreground();
            if (native is { } window)
            {
                if (previous is not null && window != (previous.Window, previous.Focus)) return false;
                if (isBrowser(window.Window))
                {
                    var current = await observe();
                    bool ready = current is not null && window == (current.Window, current.Focus)
                        && foreground() == window && Matches(app, expectedUrl, current, readAppId);
                    if (previous is not null)
                    {
                        // 照合した後に入力欄が変わった場合、この試行では貼り付けない。
                        return ready && current == previous && watch.Elapsed < timeout && clipboard() == sequence
                            && stillActive?.Invoke() != false && paste(window.Window, window.Focus, sequence);
                    }
                    if (ready) previous = current;
                }
                else if (window.Window != previousWindow) return false;
            }
            else if (previous is not null) return false;
            await Task.Delay(125);
        }
        return false;
    }

    private static bool Matches(ExternalApplication app, Uri expectedUrl, WebPasteFocus current, Func<long, string?> readAppId)
    {
        if (!Uri.TryCreate(current.DocumentUrl, UriKind.Absolute, out var observed) ||
            !string.Equals(expectedUrl.AbsoluteUri, observed.AbsoluteUri, StringComparison.Ordinal)) return false;
        if (app.InstalledWebAppId is { } appId && !string.Equals(appId, readAppId(current.Window), StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.IsNullOrEmpty(app.WebPasteControlName)) return current.DocumentFocused;
        return !current.DocumentFocused && (current.ControlName == app.WebPasteControlName || current.ControlId == app.WebPasteControlName);
    }
}

internal static class WebPasteInput
{
    internal const uint InputMarker = KeyboardHook.WebPasteInputMarker;

    internal static (long Window, long Focus)? ReadForeground()
    {
        nint window = GetForegroundWindow();
        if (window == 0) return null;
        var gui = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(window, out _), ref gui) ||
            gui.Active != window || gui.Focus == 0 || (gui.Flags & 0x1E) != 0 || GetForegroundWindow() != window) return null;
        return (window.ToInt64(), gui.Focus.ToInt64());
    }

    internal static bool IsBrowser(long window)
    {
        GetWindowThreadProcessId((nint)window, out uint pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName.ToUpperInvariant() is "CHROME" or "MSEDGE" or "CHROMIUM";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    internal static bool Paste(long window, long focus, uint sequence)
    {
        if (new[] { 1, 2, 4, 16, 17, 18, 0x5B, 0x5C, 0x56 }.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0)
            || ReadForeground() != (window, focus) || ClipboardSequence() != sequence) return false;
        Input[] inputs = [Key(17), Key(0x56), Key(0x56, up: true), Key(17, up: true)];
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent > 0 && sent < (uint)inputs.Length)
        {
            // 部分的に挿入された押下だけを解放する。貼り付けキーを再送しない。
            if (sent == 2) SendInput(1, [Key(0x56, up: true)], Marshal.SizeOf<Input>());
            SendInput(1, [Key(17, up: true)], Marshal.SizeOf<Input>());
        }
        return sent == inputs.Length;

        static Input Key(ushort code, bool up = false) =>
            new() { Type = 1, Data = new InputData { Key = new KeyboardInput { VirtualKey = code, Flags = up ? 2u : 0, Extra = InputMarker } } };
    }

    internal static string? ReadAppId(long window)
    {
        Guid iid = typeof(IWindowPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow((nint)window, in iid, out var store) < 0 || store is null) return null;
        PropVariant value = default;
        try
        {
            var key = new PropertyKey { Format = new("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), Id = 5 };
            return store.GetValue(in key, out value) >= 0 && value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
        }
        finally { PropVariantClear(ref value); Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        internal int Size;
        internal uint Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal int Left, Top, Right, Bottom;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Input { internal uint Type; internal InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] internal KeyboardInput Key;
        [FieldOffset(0)] internal MouseInput Mouse; // unionのサイズとポインタ境界をネイティブINPUTに合わせる。
    }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { internal ushort VirtualKey, Scan; internal uint Flags, Time; internal nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { internal int X, Y; internal uint MouseData, Flags, Time; internal nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { internal Guid Format; internal uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant { [FieldOffset(0)] internal ushort Type; [FieldOffset(8)] internal nint Pointer; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWindowPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
    }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")] internal static extern uint ClipboardSequence();
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window, in Guid iid, out IWindowPropertyStore? store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
}

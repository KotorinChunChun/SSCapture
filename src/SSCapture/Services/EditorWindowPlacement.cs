using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SSCapture.Services;

// 「編集」で開いたMSペイントのウィンドウを、メインのモニターに表示する。
// ペイントは前回閉じた位置に開くため、別のモニターに出たときだけ、大きさを保ってメインのモニターの作業領域へ移す。
internal static partial class EditorWindowPlacement
{
    private static readonly TimeSpan WaitForWindow = TimeSpan.FromSeconds(10);
    // ペイントが表示の直後に自分で位置を戻すことがあるため、表示されてからもしばらく確かめる。
    private static readonly TimeSpan WatchAfterMove = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    internal static bool IsPaint(string executable) =>
        string.Equals(Path.GetFileName(executable), "mspaint.exe", StringComparison.OrdinalIgnoreCase);

    // ウィンドウがメインのモニターの外にあるときの移動先。メインのモニターにあるときはnull。
    // 大きさは作業領域に収まる範囲で保ち、作業領域の中央に置く。
    internal static Rectangle? Target(Rectangle window, Rectangle primaryWorkArea, bool onPrimary)
    {
        if (onPrimary || primaryWorkArea.Width <= 0 || primaryWorkArea.Height <= 0) return null;
        int width = Math.Clamp(window.Width, 1, primaryWorkArea.Width);
        int height = Math.Clamp(window.Height, 1, primaryWorkArea.Height);
        return new Rectangle(primaryWorkArea.Left + (primaryWorkArea.Width - width) / 2,
            primaryWorkArea.Top + (primaryWorkArea.Height - height) / 2, width, height);
    }

    // 起動したペイントのウィンドウが現れるのを待ち、メインのモニターへ移す。起動元の処理は待たせない。
    internal static void Follow(int processId, DateTime launchedAt) => _ = Task.Run(async () =>
    {
        try { await FollowAsync(processId, launchedAt); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception) { }
    });

    private static async Task FollowAsync(int processId, DateTime launchedAt)
    {
        var watch = Stopwatch.StartNew();
        TimeSpan? shownAt = null;
        while (watch.Elapsed < WaitForWindow)
        {
            nint window = FindWindow(processId, launchedAt);
            if (window != 0)
            {
                MoveToPrimary(window);
                shownAt ??= watch.Elapsed;
                if (watch.Elapsed - shownAt >= WatchAfterMove) return;
            }
            await Task.Delay(PollInterval);
        }
    }

    // 起動したプロセスの表示中のウィンドウ。アプリ実行エイリアス経由で別のプロセスが開いた場合は、
    // 起動後に開始したペイントのプロセスのウィンドウを探す。
    private static nint FindWindow(int processId, DateTime launchedAt)
    {
        foreach (var process in Candidates(processId, launchedAt))
            using (process)
            {
                process.Refresh();
                nint window = process.MainWindowHandle;
                if (window != 0 && IsWindowVisible(window)) return window;
            }
        return 0;
    }

    private static IEnumerable<Process> Candidates(int processId, DateTime launchedAt)
    {
        Process? launched = null;
        try { launched = Process.GetProcessById(processId); }
        catch (ArgumentException) { }
        if (launched is not null) yield return launched;
        foreach (var process in Process.GetProcessesByName("mspaint"))
        {
            bool started;
            try { started = process.Id != processId && process.StartTime >= launchedAt.AddSeconds(-1); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { started = false; }
            if (started) yield return process;
            else process.Dispose();
        }
    }

    // メインのモニター以外にあれば移す。移したときはtrue。
    private static bool MoveToPrimary(nint window)
    {
        if (Screen.PrimaryScreen is not { } primary || !GetWindowRect(window, out var rect)) return false;
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (Target(bounds, primary.WorkingArea, Screen.FromHandle(window).Primary) is not { } target) return false;
        bool maximized = IsZoomed(window);
        if (maximized) ShowWindow(window, 9); // SW_RESTORE
        if (maximized && GetWindowRect(window, out rect))
            target = Target(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), primary.WorkingArea, false)!.Value;
        const uint flags = 0x0004 | 0x0010; // SWP_NOZORDER | SWP_NOACTIVATE
        SetWindowPos(window, 0, target.Left, target.Top, target.Width, target.Height, flags);
        if (maximized) ShowWindow(window, 3); // SW_MAXIMIZE
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out NativeRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}

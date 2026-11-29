using System.ComponentModel;
using System.Diagnostics;
using SSCapture.Capture;

namespace SSCapture.Services;

internal sealed record CaptureWindowName(string? Title, string? Executable)
{
    internal static CaptureWindow? Single(IEnumerable<CaptureWindow> windows)
    {
        var targets = windows.DistinctBy(window => (window.Handle, window.ProcessId, window.ThreadId)).Take(2).ToArray();
        return targets.Length == 1 ? targets[0] : null;
    }

    internal static CaptureWindowName? FromSource(CaptureReplaySource? source,
        Func<CaptureWindow, CaptureWindowName?>? read = null)
    {
        CaptureWindow? target = source switch
        {
            CaptureReplaySource.Windows { Targets.Count: 1 } windows => windows.Targets[0],
            CaptureReplaySource.Control control => control.Window,
            CaptureReplaySource.ControlGroup controls => Single(controls.Targets.Select(control => control.Window)),
            CaptureReplaySource.Scroll scroll => scroll.Target,
            _ => null
        };
        return target is null ? null : (read ?? Read)(target);
    }

    internal static CaptureWindowName? Read(CaptureWindow? target)
    {
        if (target is null) return null;
        string? executable = null;
        if (target.ProcessId is > 0 and <= int.MaxValue && CaptureNative.MatchesWindowIdentity(target))
        {
            try
            {
                using var process = Process.GetProcessById((int)target.ProcessId);
                string? path = process.MainModule?.FileName;
                if (CaptureNative.MatchesWindowIdentity(target)) executable = Path.GetFileName(path);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // 選択後にプロセスが終了した場合や参照権限がない場合は、実行ファイル名だけ欠損扱いにする。
            }
        }
        return new(target.Title, executable);
    }
}

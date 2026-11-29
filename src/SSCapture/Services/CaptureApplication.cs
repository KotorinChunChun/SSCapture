using System.ComponentModel;
using System.Diagnostics;
using SSCapture.Capture;

namespace SSCapture.Services;

internal sealed record CaptureApplication(string Name, string Executable)
{
    internal const string ModeLabel = "アプリを指定して撮影";

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 256 || Name.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(Executable) || Executable.Length is < 5 or > 255
            || !Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || Executable.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("対象アプリの名前または実行ファイル名が正しくありません。");
    }

    internal static IReadOnlyList<ApplicationCaptureWindow> ReadWindows()
    {
        var named = new Dictionary<uint, CaptureApplication?>();
        var windows = new List<ApplicationCaptureWindow>();
        foreach (var window in CaptureNative.EnumerateCaptureWindows())
        {
            if (window.ProcessId == (uint)Environment.ProcessId || string.IsNullOrWhiteSpace(window.Title)
                || !CaptureNative.MatchesWindowIdentity(window)) continue;
            if (!named.TryGetValue(window.ProcessId, out var application))
                named[window.ProcessId] = application = ReadApplication(window.ProcessId);
            if (application is not null && CaptureNative.MatchesWindowIdentity(window))
                windows.Add(new(application, window));
        }
        return windows;
    }

    private static CaptureApplication? ReadApplication(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById(checked((int)processId));
            string processName = process.ProcessName;
            string executable = processName + ".exe";
            string name = processName;
            try
            {
                if (process.MainModule is { } module)
                {
                    executable = Path.GetFileName(module.FileName);
                    string? description = module.FileVersionInfo.FileDescription?.Trim();
                    if (description is { Length: > 0 and <= 256 } && !description.Any(char.IsControl))
                        name = description;
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or IOException
                or UnauthorizedAccessException)
            {
                // 管理者権限のプロセスなどで詳細を読めなくても、取得できたプロセス名を使う。
            }
            var application = new CaptureApplication(name, executable);
            application.Validate();
            return application;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or OverflowException or NotSupportedException)
        {
            return null;
        }
    }

    internal CaptureWindow? PickWindow(IEnumerable<ApplicationCaptureWindow> windows,
        Func<IReadOnlyList<ApplicationCaptureWindow>, CaptureWindow?> choose)
    {
        Validate();
        var matches = windows.Where(window => StringComparer.OrdinalIgnoreCase.Equals(window.Application.Executable, Executable))
            .DistinctBy(window => (window.Window.Handle, window.Window.ProcessId, window.Window.ThreadId)).ToArray();
        return matches.Length switch
        {
            0 => throw new InvalidOperationException($"「{Name}」の撮影可能なウィンドウが見つかりません。対象アプリを起動し、ウィンドウを表示してから撮影し直してください。"),
            1 => matches[0].Window,
            _ => choose(matches)
        };
    }
}

internal sealed record ApplicationCaptureWindow(CaptureApplication Application, CaptureWindow Window)
{
    public override string ToString() => $"{Application.Name} — {Window.Title}";
}

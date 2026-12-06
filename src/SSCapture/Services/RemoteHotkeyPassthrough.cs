using System.Runtime.InteropServices;

namespace SSCapture.Services;

internal sealed class RemoteHotkeyPassthrough(IEnumerable<string> applicationNames)
{
    internal const int MaximumApplications = 128;
    internal const int MaximumNameLength = 255;
    private readonly HashSet<string> names = new(applicationNames.Select(name => name.Trim()), StringComparer.OrdinalIgnoreCase);

    internal static string[] ReadApplications(IEnumerable<string> values)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (string value in values)
        {
            string name = value?.Trim() ?? "";
            if (name.Length == 0) continue;
            if (name.Length is <= 4 or > MaximumNameLength || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"実行ファイル名「{name}」は、拡張子 .exe を含むファイル名で指定してください。");
            if (!names.Add(name))
                throw new ArgumentException($"実行ファイル名「{name}」が重複しています。");
            if (result.Count == MaximumApplications)
                throw new ArgumentException($"リモート接続アプリは{MaximumApplications}件まで登録できます。");
            result.Add(name);
        }
        return result.ToArray();
    }

    internal static string[] ValidateApplications(string[]? applicationNames)
    {
        if (applicationNames is null)
            throw new ArgumentException("リモート接続アプリの実行ファイル名が空欄です。");
        string[] names = ReadApplications(applicationNames);
        if (names.Length != applicationNames.Length)
            throw new ArgumentException("リモート接続アプリの実行ファイル名が空欄です。");
        return names;
    }

    internal bool MatchesExecutable(string? path) => path is not null && names.Contains(Path.GetFileName(path));

    internal bool MatchesForeground()
    {
        nint window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out int processId) == 0 || processId <= 0)
            return false;
        string? executable = HotkeyBridgeProcess.ReadExecutablePath(processId);
        return MatchesExecutable(executable) && GetForegroundWindow() == window;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);
}

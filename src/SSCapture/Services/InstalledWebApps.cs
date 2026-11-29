using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SSCapture.Services;

internal sealed record InstalledWebApp(string Id, string Name);

internal static partial class InstalledWebApps
{
    private const string AppsFolder = "shell:AppsFolder";

    [GeneratedRegex(@"\A(?:Chrome|Chromium|MSEdge)\._crx_[a-p]{32}(?:\.[A-Za-z0-9.]+)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppIdPattern();

    internal static bool IsAppId(string? value) => value is { Length: > 0 and <= 128 } && AppIdPattern().IsMatch(value);

    internal static IReadOnlyList<InstalledWebApp> Read()
    {
        var apps = new List<InstalledWebApp>();
        object? shell = null, folder = null, items = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!);
            folder = ((dynamic)shell!).NameSpace(AppsFolder);
            if (folder is null) return apps;
            items = ((dynamic)folder).Items();
            int count = ((dynamic)items!).Count;
            for (int i = 0; i < count; i++)
            {
                object? item = ((dynamic)items).Item(i);
                if (item is null) continue;
                try
                {
                    string? id = ((dynamic)item).ExtendedProperty("System.AppUserModel.ID") as string;
                    if (IsAppId(id) && ((dynamic)item).Name is string { Length: > 0 } name)
                        apps.Add(new(id!, name));
                }
                finally { Release(item); }
            }
            return apps.DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase)
                .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(app => app.Id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            throw new IOException("Windowsからインストール済みPWAの一覧を取得できません。", ex);
        }
        finally { Release(items); Release(folder); Release(shell); }
    }

    internal static ProcessStartInfo StartInfo(string id, IReadOnlyList<InstalledWebApp> installed)
    {
        if (!IsAppId(id) || !installed.Any(app => string.Equals(app.Id, id, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("登録したPWAがWindowsに見つかりません。外部アプリで選び直してください。");
        return new($"{AppsFolder}\\{id}") { UseShellExecute = true };
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}

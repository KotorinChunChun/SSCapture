using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Windows.Management.Deployment;

namespace SSCapture.Services;

internal sealed record InstalledWebApp(string Id, string Name);

internal static partial class InstalledWebApps
{
    private const string AppsFolder = "shell:AppsFolder";

    [GeneratedRegex(@"\A(?:Chrome|Chromium|MSEdge)\._crx_[a-p]{32}(?:\.[A-Za-z0-9.]+)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BrowserAppIdPattern();

    [GeneratedRegex(@"\A(?<family>[A-Za-z0-9.-]{3,50}_[a-z0-9]{13})!(?<application>[A-Za-z0-9][A-Za-z0-9.]{0,63})\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackagedAppIdPattern();

    [GeneratedRegex(@"(?:\A|\s)--app-id=[a-p]{32}(?:\s|\z)", RegexOptions.CultureInvariant)]
    private static partial Regex EdgeAppParameter();

    internal static bool IsAppId(string? value) => value is { Length: > 0 and <= 128 }
        && (BrowserAppIdPattern().IsMatch(value) || PackagedAppIdPattern().IsMatch(value));

    internal static IReadOnlyList<InstalledWebApp> Read()
    {
        var apps = new List<InstalledWebApp>();
        object? shell = null, folder = null, items = null;
        PackageManager? packages = null;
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
                    if (id is { Length: > 0 and <= 128 } &&
                        (BrowserAppIdPattern().IsMatch(id) || IsPackagedEdgePwa(id, ref packages)) &&
                        ((dynamic)item).Name is string { Length: > 0 } name)
                        apps.Add(new(id, name));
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

    private static bool IsPackagedEdgePwa(string appId, ref PackageManager? packages)
    {
        var id = PackagedAppIdPattern().Match(appId);
        if (!id.Success) return false;
        try
        {
            packages ??= new PackageManager();
            return packages.FindPackagesForUser("", id.Groups["family"].Value)
                .Any(package => HasEdgePwaManifest(package.InstalledLocation.Path, id.Groups["application"].Value));
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        { return false; }
    }

    private static bool HasEdgePwaManifest(string location, string applicationId)
    {
        try
        {
            using var reader = XmlReader.Create(Path.Combine(location, "AppxManifest.xml"),
                new XmlReaderSettings { MaxCharactersInDocument = 1024 * 1024 });
            return IsEdgePwaManifest(XDocument.Load(reader), applicationId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        { return false; }
    }

    internal static bool IsEdgePwaManifest(XDocument document, string applicationId)
    {
        XNamespace foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        XNamespace hosted = "http://schemas.microsoft.com/appx/manifest/uap/windows10/10";
        var package = document.Root;
        if (package?.Name != foundation + "Package") return false;
        bool hasEdgeHost = package.Element(foundation + "Dependencies")?.Elements(hosted + "HostRuntimeDependency")
            .Any(dependency => ((string?)dependency.Attribute("Name") is
                "Microsoft.MicrosoftEdge.Stable" or "Microsoft.MicrosoftEdge.Beta" or "Microsoft.MicrosoftEdge.Dev" or "Microsoft.MicrosoftEdge.Canary")
                && (string?)dependency.Attribute("Publisher") == "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US") == true;
        return hasEdgeHost && package.Element(foundation + "Applications")?.Elements(foundation + "Application")
            .Any(app => string.Equals((string?)app.Attribute("Id"), applicationId, StringComparison.OrdinalIgnoreCase)
                && (string?)app.Attribute(hosted + "HostId") == "PWA"
                && EdgeAppParameter().IsMatch((string?)app.Attribute(hosted + "Parameters") ?? "")) == true;
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}

using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace SSCapture.Services;

internal sealed record AdobePhotosPackage(string FamilyName, string FullName, bool IsBundle);
internal sealed record AdobePhotosInstallation(bool DesktopRegistration, bool PackageFound, string? RemovalTarget)
{
    internal bool Detected => DesktopRegistration || PackageFound;
}
internal enum AdobePhotosResult { Applied, AlreadyApplied, Cancelled, TargetChanged, Unverified }

internal interface IAdobePhotosWindows
{
    IReadOnlyList<AdobePhotosPackage> ListCurrentUserPackages();
    bool HasDesktopRegistration();
    Task RemoveCurrentUserPackage(string fullName);
    bool IsAcrobatPolicyEnabled();
    bool HasAcrobatPolicyValue();
    Task WriteAcrobatPolicy(bool enable);
}

internal sealed class AdobeExpressPhotos(IAdobePhotosWindows windows)
{
    internal const string Product = "Adobe Express Photos";
    internal const string PackageFamily = "AdobeSystemsIncorporated.AdobePhotoshopExpress_ynb6jyjzte8ga";
    internal const string PolicySubKey = @"SOFTWARE\Policies\Adobe\Adobe Acrobat\DC\FeatureLockDown";
    internal const string PolicyValue = "bDisableHarmonyInstallationFeature";

    internal AdobePhotosInstallation Inspect()
    {
        var packages = FindPackages();
        return new(windows.HasDesktopRegistration(), packages.Length > 0, RemovalTarget(packages));
    }

    internal bool IsAcrobatPolicyEnabled() => windows.IsAcrobatPolicyEnabled();

    internal async Task<AdobePhotosResult> Uninstall(string confirmedFullName)
    {
        string? target = RemovalTarget(FindPackages());
        if (target is null || !string.Equals(target, confirmedFullName, StringComparison.OrdinalIgnoreCase))
            return AdobePhotosResult.TargetChanged;

        await windows.RemoveCurrentUserPackage(target);
        return FindPackages().Length == 0 ? AdobePhotosResult.Applied : AdobePhotosResult.Unverified;
    }

    internal async Task<AdobePhotosResult> SetAcrobatInstallationBlock(bool enable)
    {
        if (windows.IsAcrobatPolicyEnabled() == enable)
            return enable ? AdobePhotosResult.AlreadyApplied : AdobePhotosResult.TargetChanged;
        try { await windows.WriteAcrobatPolicy(enable); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return AdobePhotosResult.Cancelled; }
        bool verified = enable ? windows.IsAcrobatPolicyEnabled() : !windows.HasAcrobatPolicyValue();
        return verified ? AdobePhotosResult.Applied : AdobePhotosResult.Unverified;
    }

    private AdobePhotosPackage[] FindPackages() => windows.ListCurrentUserPackages()
        .Where(package => string.Equals(package.FamilyName, PackageFamily, StringComparison.OrdinalIgnoreCase))
        .ToArray();

    private static string? RemovalTarget(AdobePhotosPackage[] packages)
    {
        // Windows can report both the bundle and its main package for one installation.
        var bundles = packages.Where(package => package.IsBundle).ToArray();
        if (bundles.Length > 0) return bundles.Length == 1 ? bundles[0].FullName : null;
        return packages.Length == 1 ? packages[0].FullName : null;
    }
}

internal sealed class AdobePhotosWindows : IAdobePhotosWindows
{
    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<AdobePhotosPackage> ListCurrentUserPackages() => new PackageManager()
        .FindPackagesForUserWithPackageTypes("", AdobeExpressPhotos.PackageFamily, PackageTypes.Main | PackageTypes.Bundle)
        .Select(package => new AdobePhotosPackage(package.Id.FamilyName, package.Id.FullName, package.IsBundle))
        .ToArray();

    public bool HasDesktopRegistration()
    {
        RegistryView[] views = Environment.Is64BitOperatingSystem
            ? [RegistryView.Registry64, RegistryView.Registry32] : [RegistryView.Registry32];
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in views)
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(UninstallSubKey);
            if (uninstall is null) continue;
            foreach (string name in uninstall.GetSubKeyNames())
            {
                using var app = uninstall.OpenSubKey(name);
                if (app is not null && IsDesktopRegistration(app.GetValue("DisplayName") as string, app.GetValue("Publisher") as string))
                    return true;
            }
        }
        return false;
    }

    internal static bool IsDesktopRegistration(string? displayName, string? publisher) =>
        (string.Equals(displayName, AdobeExpressPhotos.Product, StringComparison.OrdinalIgnoreCase)
            || string.Equals(displayName, "Adobe Photoshop Express", StringComparison.OrdinalIgnoreCase))
        && (string.Equals(publisher, "Adobe Inc.", StringComparison.OrdinalIgnoreCase)
            || string.Equals(publisher, "Adobe Systems Incorporated", StringComparison.OrdinalIgnoreCase));

    public async Task RemoveCurrentUserPackage(string fullName)
    {
        var result = await new PackageManager().RemovePackageAsync(fullName, RemovalOptions.None);
        if (result.ExtendedErrorCode is { HResult: not 0 } error)
            throw new IOException(result.ErrorText, error);
    }

    private static RegistryKey? OpenAcrobatPolicy()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
            Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32);
        return root.OpenSubKey(AdobeExpressPhotos.PolicySubKey);
    }

    public bool IsAcrobatPolicyEnabled()
    {
        using var policy = OpenAcrobatPolicy();
        return policy?.GetValue(AdobeExpressPhotos.PolicyValue) is int value && value == 1
            && policy.GetValueKind(AdobeExpressPhotos.PolicyValue) == RegistryValueKind.DWord;
    }

    public bool HasAcrobatPolicyValue()
    {
        using var policy = OpenAcrobatPolicy();
        return policy?.GetValueNames().Contains(AdobeExpressPhotos.PolicyValue, StringComparer.OrdinalIgnoreCase) == true;
    }

    internal static ProcessStartInfo AcrobatPolicyCommand(bool is64Bit, bool enable) => new()
    {
        FileName = Path.Combine(Environment.SystemDirectory, "reg.exe"),
        Arguments = $"{(enable ? "add" : "delete")} \"HKLM\\{AdobeExpressPhotos.PolicySubKey}\" /v {AdobeExpressPhotos.PolicyValue}"
            + $"{(enable ? " /t REG_DWORD /d 1" : "")} /f /reg:{(is64Bit ? 64 : 32)}",
        WorkingDirectory = Environment.SystemDirectory,
        UseShellExecute = true,
        Verb = "runas",
        WindowStyle = ProcessWindowStyle.Hidden
    };

    public async Task WriteAcrobatPolicy(bool enable)
    {
        using var process = Process.Start(AcrobatPolicyCommand(Environment.Is64BitOperatingSystem, enable))
            ?? throw new IOException("Windowsのレジストリ変更を開始できませんでした。");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException($"Windowsのレジストリ変更に失敗しました（終了コード {process.ExitCode}）。");
    }
}

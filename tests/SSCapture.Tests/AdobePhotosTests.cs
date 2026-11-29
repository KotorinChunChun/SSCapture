using System.ComponentModel;
using SSCapture.Services;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void AdobePhotosTests()
    {
        const string fullName = "AdobeSystemsIncorporated.AdobePhotoshopExpress_2026.1104.1.0_x64__ynb6jyjzte8ga";
        const string bundleName = "AdobeSystemsIncorporated.AdobePhotoshopExpress_2026.1104.1.0_neutral_~_ynb6jyjzte8ga";
        var main = new AdobePhotosPackage(AdobeExpressPhotos.PackageFamily, fullName, false);
        var bundle = new AdobePhotosPackage(AdobeExpressPhotos.PackageFamily, bundleName, true);
        var unrelated = new AdobePhotosPackage("AdobeSystemsIncorporated.AdobeExpress_ynb6jyjzte8ga", "unrelated", false);

        Run("Adobe Photosの製品ID以外は削除せず、デスクトップ登録はWindowsの案内に留める", () =>
        {
            var windows = new AdobePhotosTestWindows { Packages = [unrelated], DesktopRegistration = true };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(new AdobePhotosInstallation(true, false, null), adobe.Inspect());
            Equal(AdobePhotosResult.TargetChanged, adobe.Uninstall(unrelated.FullName).GetAwaiter().GetResult());
            Equal<string?>(null, windows.RemovedPackage);
            Check(AdobePhotosWindows.IsDesktopRegistration("Adobe Express Photos", "Adobe Inc."), "現行名を検出しません");
            Check(AdobePhotosWindows.IsDesktopRegistration("Adobe Photoshop Express", "Adobe Systems Incorporated"), "旧名を検出しません");
            Check(!AdobePhotosWindows.IsDesktopRegistration("Adobe Express Photos", "Other publisher"), "発行元の異なる製品を検出しました");
            Check(!AdobePhotosWindows.IsDesktopRegistration("Adobe Express", "Adobe Inc."), "別製品を検出しました");
            Check(!AdobePhotosWindows.IsDesktopRegistration("Adobe Express Photos Plugin", "Adobe Inc."), "部分一致を検出しました");
        });
        Run("Adobe Photosのバンドルだけを指定し、削除後に対象パッケージの有無を再取得する", () =>
        {
            var windows = new AdobePhotosTestWindows { Packages = [unrelated, main, bundle], PackagesAfterRemoval = [unrelated] };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(new AdobePhotosInstallation(false, true, bundleName), adobe.Inspect());
            Equal(AdobePhotosResult.Applied, adobe.Uninstall(bundleName).GetAwaiter().GetResult());
            Equal(bundleName, windows.RemovedPackage);
            Equal(unrelated, windows.Packages.Single());
            Equal(0, windows.PolicyWrites);
        });
        Run("Adobe Photosの確認後に対象が変わった場合や候補が複数の場合は削除しない", () =>
        {
            var windows = new AdobePhotosTestWindows { Packages = [main] };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(fullName, adobe.Inspect().RemovalTarget);
            var replacement = main with { FullName = fullName.Replace("1104", "1105", StringComparison.Ordinal) };
            windows.Packages = [replacement];
            Equal(AdobePhotosResult.TargetChanged, adobe.Uninstall(fullName).GetAwaiter().GetResult());
            windows.Packages = [main, replacement];
            Equal<string?>(null, adobe.Inspect().RemovalTarget);
            Equal(AdobePhotosResult.TargetChanged, adobe.Uninstall(fullName).GetAwaiter().GetResult());
            Equal<string?>(null, windows.RemovedPackage);
        });
        Run("Adobe Photosの対象が削除後に残っている場合は成功扱いにしない", () =>
        {
            var windows = new AdobePhotosTestWindows { Packages = [main] };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(AdobePhotosResult.Unverified, adobe.Uninstall(fullName).GetAwaiter().GetResult());
            Equal(fullName, windows.RemovedPackage);
        });
        Run("Acrobatの導入拒否を再読込で確認し、適用済みなら書き込まない", () =>
        {
            var windows = new AdobePhotosTestWindows { EnablePolicyOnWrite = true };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(false, adobe.IsAcrobatPolicyEnabled());
            Equal(AdobePhotosResult.Applied, adobe.BlockAcrobatInstallation().GetAwaiter().GetResult());
            Equal(true, adobe.IsAcrobatPolicyEnabled());
            Equal(AdobePhotosResult.AlreadyApplied, adobe.BlockAcrobatInstallation().GetAwaiter().GetResult());
            Equal(1, windows.PolicyWrites);
            Equal<string?>(null, windows.RemovedPackage);
        });
        Run("Acrobatの導入拒否はUAC取消と設定値未反映を区別する", () =>
        {
            var windows = new AdobePhotosTestWindows { CancelPolicyWrite = true };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(AdobePhotosResult.Cancelled, adobe.BlockAcrobatInstallation().GetAwaiter().GetResult());
            windows.CancelPolicyWrite = false;
            Equal(AdobePhotosResult.Unverified, adobe.BlockAcrobatInstallation().GetAwaiter().GetResult());
            Equal(false, adobe.IsAcrobatPolicyEnabled());
        });
        Run("Acrobatの導入拒否コマンドはAdobe公式のHKLM値だけを指定する", () =>
        {
            var command = AdobePhotosWindows.AcrobatPolicyCommand(is64Bit: true);
            Equal(Path.Combine(Environment.SystemDirectory, "reg.exe"), command.FileName);
            Equal(Environment.SystemDirectory, command.WorkingDirectory);
            Equal("runas", command.Verb);
            Equal(true, command.UseShellExecute);
            const string args = "add \"HKLM\\SOFTWARE\\Policies\\Adobe\\Adobe Acrobat\\DC\\FeatureLockDown\" /v bDisableHarmonyInstallationFeature /t REG_DWORD /d 1 /f";
            Equal(args + " /reg:64", command.Arguments);
            Equal(args + " /reg:32", AdobePhotosWindows.AcrobatPolicyCommand(is64Bit: false).Arguments);
        });
    }

    private sealed class AdobePhotosTestWindows : IAdobePhotosWindows
    {
        internal AdobePhotosPackage[] Packages { get; set; } = [];
        internal AdobePhotosPackage[]? PackagesAfterRemoval { get; init; }
        internal bool DesktopRegistration { get; init; }
        internal bool CancelPolicyWrite { get; set; }
        internal bool EnablePolicyOnWrite { get; init; }
        internal int PolicyWrites { get; private set; }
        internal string? RemovedPackage { get; private set; }
        private bool policyEnabled;

        public IReadOnlyList<AdobePhotosPackage> ListCurrentUserPackages() => Packages;
        public bool HasDesktopRegistration() => DesktopRegistration;
        public Task RemoveCurrentUserPackage(string fullName)
        {
            RemovedPackage = fullName;
            if (PackagesAfterRemoval is { } afterRemoval) Packages = afterRemoval;
            return Task.CompletedTask;
        }
        public bool IsAcrobatPolicyEnabled() => policyEnabled;
        public Task WriteAcrobatPolicy()
        {
            PolicyWrites++;
            if (CancelPolicyWrite) throw new Win32Exception(1223);
            policyEnabled = EnablePolicyOnWrite;
            return Task.CompletedTask;
        }
    }
}

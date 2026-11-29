using System.ComponentModel;
using SSCapture.Services;
using SSCapture.UI;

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
            Equal(AdobePhotosResult.Applied, adobe.SetAcrobatInstallationBlock(true).GetAwaiter().GetResult());
            Equal(true, adobe.IsAcrobatPolicyEnabled());
            Equal(AdobePhotosResult.AlreadyApplied, adobe.SetAcrobatInstallationBlock(true).GetAwaiter().GetResult());
            Equal(1, windows.PolicyWrites);
            Equal(AdobePhotosResult.Applied, adobe.SetAcrobatInstallationBlock(false).GetAwaiter().GetResult());
            Check(!windows.HasAcrobatPolicyValue(), "値が削除されていません");
            Equal(AdobePhotosResult.TargetChanged, adobe.SetAcrobatInstallationBlock(false).GetAwaiter().GetResult());
            Equal(2, windows.PolicyWrites);
            Equal<string?>(null, windows.RemovedPackage);
        });
        Run("Acrobatの導入拒否はUAC取消と設定値未反映を区別する", () =>
        {
            var windows = new AdobePhotosTestWindows { CancelPolicyWrite = true };
            var adobe = new AdobeExpressPhotos(windows);
            Equal(AdobePhotosResult.Cancelled, adobe.SetAcrobatInstallationBlock(true).GetAwaiter().GetResult());
            windows.CancelPolicyWrite = false;
            Equal(AdobePhotosResult.Unverified, adobe.SetAcrobatInstallationBlock(true).GetAwaiter().GetResult());
            Equal(false, adobe.IsAcrobatPolicyEnabled());
        });
        Run("Acrobatの導入拒否コマンドはAdobe公式のHKLM値だけを指定する", () =>
        {
            var command = AdobePhotosWindows.AcrobatPolicyCommand(is64Bit: true, enable: true);
            Equal(Path.Combine(Environment.SystemDirectory, "reg.exe"), command.FileName);
            Equal(Environment.SystemDirectory, command.WorkingDirectory);
            Equal("runas", command.Verb);
            Equal(true, command.UseShellExecute);
            const string args = "add \"HKLM\\SOFTWARE\\Policies\\Adobe\\Adobe Acrobat\\DC\\FeatureLockDown\" /v bDisableHarmonyInstallationFeature /t REG_DWORD /d 1 /f";
            Equal(args + " /reg:64", command.Arguments);
            Equal(args + " /reg:32", AdobePhotosWindows.AcrobatPolicyCommand(is64Bit: false, enable: true).Arguments);
            Equal("delete \"HKLM\\SOFTWARE\\Policies\\Adobe\\Adobe Acrobat\\DC\\FeatureLockDown\" /v bDisableHarmonyInstallationFeature /f /reg:64",
                AdobePhotosWindows.AcrobatPolicyCommand(is64Bit: true, enable: false).Arguments);
        });
        Run("競合ツール対策は検出結果と対象操作を表示し拒否設定の状態に応じて追加・削除を切り替える", () =>
        {
            var windows = new AdobePhotosTestWindows { EnablePolicyOnWrite = true };
            var adobe = new AdobeExpressPhotos(windows);
            using var form = new AdobePhotosForm(adobe);
            ReadStatus();
            Equal("◯検出されませんでした。", Find("AdobePhotosInstallation").Text);
            var remove = Find("UninstallAdobePhotos");
            var block = Find("BlockAdobePhotosAcrobatInstall");
            var close = Find("CloseAdobePhotos");
            Equal("Adobe Express Photosのアンインストール", remove.Text);
            Check(!remove.Enabled && block.Enabled, "未導入時の操作が不正です。");
            Equal("Adobe Express Photosの自動インストール拒否設定を追加", block.Text);
            Equal("閉じる", close.Text);
            Equal(AnchorStyles.Right, close.Anchor);
            Check(Descendants(form).OfType<Button>().Count() == 3, "補助ボタンが残っています。");
            windows.Packages = [main];
            adobe.SetAcrobatInstallationBlock(true).GetAwaiter().GetResult();
            ReadStatus();
            Check(remove.Enabled, "検出したパッケージのアンインストールが無効です。");
            Equal("Adobe Express Photosの自動インストール拒否設定を削除", block.Text);

            Control Find(string name) => form.Controls.Find(name, true).Single();
            void ReadStatus()
            {
                var task = form.RefreshStatusAsync();
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                while (!task.IsCompleted && deadline.Elapsed < TimeSpan.FromSeconds(4))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Check(task.IsCompleted, "導入状況を読み取れませんでした。");
                task.GetAwaiter().GetResult();
            }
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
        public bool HasAcrobatPolicyValue() => policyEnabled;
        public Task WriteAcrobatPolicy(bool enable)
        {
            PolicyWrites++;
            if (CancelPolicyWrite) throw new Win32Exception(1223);
            policyEnabled = enable && EnablePolicyOnWrite;
            return Task.CompletedTask;
        }
    }
}

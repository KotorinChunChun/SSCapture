using System.Diagnostics;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class AdobePhotosForm : BrandedForm
{
    private readonly Label installation = new() { Text = "導入状況を確認中", AutoSize = true, MaximumSize = new Size(720, 0) };
    private readonly Label shortcut = new() { AutoSize = true, MaximumSize = new Size(720, 0) };
    private readonly Label policy = new() { Text = "自動導入ポリシーを確認中", AutoSize = true, MaximumSize = new Size(720, 0) };
    private readonly Label uninstallResult = new() { AutoSize = true, MaximumSize = new Size(720, 0) };
    private readonly Label policyResult = new() { AutoSize = true, MaximumSize = new Size(720, 0) };
    private bool busy;

    internal AdobePhotosForm(AdobeExpressPhotos adobe) : base(AdobeExpressPhotos.Product)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 390);
        MinimumSize = SizeFromClientSize(ClientSize);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(14)
        };
        Controls.Add(layout);
        var remove = Button("アンインストール", "UninstallAdobePhotos");
        var installedApps = Button("Windowsのインストール済みアプリ", "OpenInstalledApps");
        var shortcutHelp = Button("撮影キーの公式手順", "AdobePhotosShortcutHelp");
        var block = Button("Acrobat経由の自動導入を拒否", "BlockAdobePhotosAcrobatInstall");
        var policyHelp = Button("導入管理の公式手順", "AdobePhotosPolicyHelp");
        var refresh = Button("再確認", "RefreshAdobePhotos");
        var close = Button("閉じる", "CloseAdobePhotos");
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        layout.Controls.AddRange([installation, shortcut, Row(shortcutHelp, remove, installedApps), uninstallResult,
            policy, Row(block, policyHelp), policyResult, Row(refresh, close)]);

        string? removalTarget = null;
        bool? policyEnabled = null;
        SetBusy(true);
        Shown += async (_, _) => await Run(RefreshStatus);
        refresh.Click += async (_, _) => await Run(RefreshStatus);
        FormClosing += (_, e) => e.Cancel = busy;
        shortcutHelp.Click += (_, _) => OpenLink(AdobeExpressPhotos.ShortcutHelp, uninstallResult);
        policyHelp.Click += (_, _) => OpenLink(AdobeExpressPhotos.DeploymentHelp, policyResult);
        installedApps.Click += (_, _) =>
        {
            if (OpenLink("ms-settings:appsfeatures", uninstallResult))
                uninstallResult.Text = "Windowsの設定で Adobe Express Photos（旧 Adobe Photoshop Express）を選んでアンインストールし、ここで再確認してください。";
        };
        remove.Click += async (_, _) =>
        {
            if (removalTarget is not { } target ||
                !Confirm("アンインストールの確認", "アンインストール",
                    "現在のWindowsユーザーから Adobe Express Photos をアンインストールします。"
                    + $"\nAdobe Express Photosでの作業を保存し、アプリを閉じてから続けてください。"
                    + $"\nアプリのローカル設定やデータが削除される場合があります。\n\n対象パッケージ\n{target}"))
                return;

            await Run(async () =>
            {
                uninstallResult.Text = "アンインストール中…";
                try
                {
                    uninstallResult.Text = await adobe.Uninstall(target) switch
                    {
                        AdobePhotosResult.Applied => "対象パッケージをアンインストールしました。",
                        AdobePhotosResult.TargetChanged => "対象パッケージが変わりました。再確認してから操作してください。",
                        _ => "処理後も対象パッケージを検出しました。Windowsの設定で確認してください。"
                    };
                }
                catch (Exception ex) { uninstallResult.Text = $"アンインストールの完了を確認できませんでした。{ex.Message}"; }
                await RefreshStatus();
            });
        };
        block.Click += async (_, _) =>
        {
            if (!Confirm("自動導入拒否の確認", "適用",
                "このPC全体にAdobeの自動導入拒否ポリシーを適用します。管理者権限が必要です。"
                + "\n対象はAdobeが指定するAcrobat／Reader経由の導入と案内です。Microsoft StoreやCreative Cloudからの個別導入は対象外です。"
                + $"\n\nHKLM\\{AdobeExpressPhotos.PolicySubKey}\n{AdobeExpressPhotos.PolicyValue} = 1（DWORD）"))
                return;

            await Run(async () =>
            {
                policyResult.Text = "ポリシーを適用中…";
                try
                {
                    policyResult.Text = await adobe.BlockAcrobatInstallation() switch
                    {
                        AdobePhotosResult.Applied => "このPCの自動導入拒否ポリシーを適用し、設定値を確認しました。",
                        AdobePhotosResult.AlreadyApplied => "自動導入拒否ポリシーは適用済みです。",
                        AdobePhotosResult.Cancelled => "管理者権限の確認がキャンセルされました。",
                        _ => "自動導入拒否ポリシーの設定値を確認できませんでした。"
                    };
                }
                catch (Exception ex) { policyResult.Text = $"自動導入拒否ポリシーを確認できませんでした。{ex.Message}"; }
                await RefreshStatus();
            });
        };

        void SetBusy(bool value)
        {
            busy = value;
            remove.Enabled = !value && removalTarget is not null;
            block.Enabled = !value && policyEnabled == false;
            refresh.Enabled = close.Enabled = shortcutHelp.Enabled = installedApps.Enabled = policyHelp.Enabled = !value;
        }

        async Task Run(Func<Task> operation)
        {
            SetBusy(true);
            try { await operation(); }
            finally { SetBusy(false); }
        }

        async Task RefreshStatus()
        {
            removalTarget = null;
            shortcut.Text = "";
            try
            {
                var state = await Task.Run(adobe.Inspect);
                removalTarget = state.RemovalTarget;
                installation.Text = state switch
                {
                    { DesktopRegistration: true, RemovalTarget: null } =>
                        "Adobe Express Photosの登録を検出しました。自動削除用のパッケージを特定できないため、Windowsの設定で対象アプリを選んでください。",
                    { DesktopRegistration: true } => "Adobe Express Photosのアンインストール登録を検出しました。",
                    { PackageFound: true, RemovalTarget: null } =>
                        "Adobe Express Photosのパッケージが複数あります。Windowsの設定で対象アプリを選んでください。",
                    { PackageFound: true } => "現在のユーザーに Adobe Express Photos のパッケージを検出しました。",
                    _ => "Adobe Express Photosの導入を検出できませんでした。"
                };
                if (state.DesktopRegistration || state.PackageFound)
                    shortcut.Text = "Adobe側でプロフィール → 設定 → 撮影ショートカットを開き、Win＋Shift＋Sで撮影する設定をオフにします。";
            }
            catch (Exception) { installation.Text = "Adobe Express Photosの導入状況を確認できませんでした。"; }

            policyEnabled = null;
            try
            {
                policyEnabled = await Task.Run(adobe.IsAcrobatPolicyEnabled);
                policy.Text = policyEnabled == true ? "Acrobat経由の自動導入拒否は適用済みです。" : "Acrobat経由の自動導入拒否は未適用です。";
            }
            catch (Exception) { policy.Text = "Acrobat経由の自動導入ポリシーを読み取れませんでした。"; }
        }
    }

    private static Button Button(string text, string name)
    {
        var button = SettingsForm.MakeButton(text, name);
        button.AutoSize = true;
        button.Margin = new Padding(0, 4, 8, 4);
        return button;
    }

    private static FlowLayoutPanel Row(params Button[] buttons)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.AddRange(buttons);
        return row;
    }

    private bool Confirm(string title, string action, string message)
    {
        using var dialog = new ConfirmAdobePhotosForm(title, action, message);
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    private static bool OpenLink(string target, Label result)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            result.Text = $"リンクを開けませんでした。{ex.Message}";
            return false;
        }
    }

    private sealed class ConfirmAdobePhotosForm : BrandedForm
    {
        internal ConfirmAdobePhotosForm(string title, string action, string message) : base(title)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(720, 266);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 2 };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new Label { Text = message, Dock = DockStyle.Fill }, 0, 0);
            var cancel = Button("キャンセル", "CancelAdobePhotosAction");
            cancel.DialogResult = DialogResult.Cancel;
            var confirm = Button(action, "ConfirmAdobePhotosAction");
            confirm.DialogResult = DialogResult.OK;
            var actions = Row(cancel, confirm);
            actions.Anchor = AnchorStyles.Right;
            layout.Controls.Add(actions, 0, 1);
            AcceptButton = CancelButton = cancel;
            ActiveControl = cancel;
        }
    }
}

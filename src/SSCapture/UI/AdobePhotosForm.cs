using System.Diagnostics;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class AdobePhotosForm : BrandedForm
{
    private readonly AdobeExpressPhotos adobe;
    private readonly Label installation = Status("AdobePhotosInstallation", "導入状況を確認中…");
    private readonly Label policy = Status("AdobePhotosPolicy", "自動インストール拒否設定を確認中…");
    private readonly Label result = Status("AdobePhotosResult", "");
    private readonly Button remove = ActionButton("Adobe Express Photosのアンインストール", "UninstallAdobePhotos");
    private readonly Button block = ActionButton("Adobe Express Photosの自動インストール拒否設定を追加", "BlockAdobePhotosAcrobatInstall");
    private readonly Button close = ActionButton("閉じる", "CloseAdobePhotos");
    private AdobePhotosInstallation? installed;
    private bool? policyEnabled;
    private bool busy;

    internal AdobePhotosForm(AdobeExpressPhotos adobe) : base("競合ツール対策")
    {
        this.adobe = adobe;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, Padding = new Padding(16, 14, 16, 12), MinimumSize = new Size(504, 0)
        };
        Controls.Add(layout);
        foreach (var control in new Control[] { installation, remove, policy, block, result, close })
            layout.Controls.Add(control);
        policy.Margin = new Padding(0, 12, 0, 0);
        close.Margin = new Padding(0, 12, 0, 0);
        close.MinimumSize = new Size(96, 36);
        close.Anchor = AnchorStyles.Right;
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        ActiveControl = close;
        result.Visible = false;
        UpdateButtons();

        Shown += async (_, _) => await RefreshStatusAsync();
        FormClosing += (_, e) => e.Cancel = busy;
        remove.Click += async (_, _) => await UninstallAsync();
        block.Click += async (_, _) => await TogglePolicyAsync();
    }

    internal Task RefreshStatusAsync() => RunAsync(ReadStatusAsync);

    private async Task ReadStatusAsync()
    {
        installed = null;
        try
        {
            installed = await Task.Run(adobe.Inspect);
            installation.Text = installed.Detected ? "Adobe Express Photosを検出しました。" : "◯検出されませんでした。";
        }
        catch (Exception) { installation.Text = "Adobe Express Photosの導入状況を確認できませんでした。"; }

        policyEnabled = null;
        try
        {
            policyEnabled = await Task.Run(adobe.IsAcrobatPolicyEnabled);
            policy.Text = policyEnabled == true ? "Acrobat経由の自動インストール拒否は設定済みです。"
                : "Acrobat経由の自動インストール拒否は未設定です。";
        }
        catch (Exception) { policy.Text = "自動インストール拒否設定を読み取れませんでした。"; }
    }

    private async Task UninstallAsync()
    {
        if (installed?.Detected != true) return;
        if (installed.RemovalTarget is not { } target)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });
                ShowResult("Windowsの設定で Adobe Express Photos（旧 Adobe Photoshop Express）を選んでアンインストールしてください。");
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { ShowResult("Windowsの設定を開けませんでした。 " + ex.Message); }
            return;
        }

        if (!Confirm("アンインストールの確認", "アンインストール",
            "現在のWindowsユーザーから Adobe Express Photos をアンインストールします。"
            + "\n作業を保存し、Adobe Express Photosを閉じてから続けてください。"
            + $"\nローカル設定やデータが削除される場合があります。\n\n対象パッケージ\n{target}"))
            return;

        await RunAsync(async () =>
        {
            ShowResult("アンインストール中…");
            try
            {
                ShowResult(await adobe.Uninstall(target) switch
                {
                    AdobePhotosResult.Applied => "Adobe Express Photosをアンインストールしました。",
                    AdobePhotosResult.TargetChanged => "対象が変わりました。検出結果を確認してください。",
                    _ => "処理後も対象を検出しました。Windowsの設定で確認してください。"
                });
            }
            catch (Exception ex) { ShowResult("アンインストールを確認できませんでした。 " + ex.Message); }
            await ReadStatusAsync();
        });
    }

    private async Task TogglePolicyAsync()
    {
        if (policyEnabled is not bool enabled) return;
        string action = enabled ? "削除" : "追加";
        if (!Confirm("自動インストール拒否設定の確認", action,
            $"このPC全体のAdobe Express Photos自動インストール拒否設定を{action}します。管理者権限が必要です。"
            + "\n対象はAcrobat／Reader経由のインストールと案内です。"
            + $"\n\nHKLM\\{AdobeExpressPhotos.PolicySubKey}\n{AdobeExpressPhotos.PolicyValue}"))
            return;

        await RunAsync(async () =>
        {
            ShowResult($"自動インストール拒否設定を{action}中…");
            try
            {
                ShowResult(await adobe.SetAcrobatInstallationBlock(!enabled) switch
                {
                    AdobePhotosResult.Applied => $"自動インストール拒否設定を{action}しました。",
                    AdobePhotosResult.AlreadyApplied => "自動インストール拒否は設定済みです。",
                    AdobePhotosResult.Cancelled => "管理者権限の確認がキャンセルされました。",
                    AdobePhotosResult.TargetChanged => "設定が変更されました。現在の状態を確認してください。",
                    _ => $"自動インストール拒否設定の{action}を確認できませんでした。"
                });
            }
            catch (Exception ex) { ShowResult($"自動インストール拒否設定を{action}できませんでした。 " + ex.Message); }
            await ReadStatusAsync();
        });
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (busy) return;
        busy = true;
        UpdateButtons();
        try { await operation(); }
        finally
        {
            busy = false;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        remove.Enabled = !busy && installed?.Detected == true;
        block.Enabled = !busy && policyEnabled.HasValue;
        block.Text = "Adobe Express Photosの自動インストール拒否設定を" + (policyEnabled == true ? "削除" : "追加");
        close.Enabled = !busy;
    }

    private void ShowResult(string message)
    {
        result.Text = message;
        result.Visible = true;
    }

    private static Label Status(string name, string text) => new()
        { Name = name, Text = text, AutoSize = true, MaximumSize = new Size(472, 0), Margin = Padding.Empty };

    private static Button ActionButton(string text, string name)
    {
        var button = SettingsForm.MakeButton(text, name);
        button.AutoSize = true;
        button.Margin = new Padding(0, 4, 0, 0);
        return button;
    }

    private bool Confirm(string title, string action, string message)
    {
        using var dialog = new ConfirmAdobePhotosForm(title, action, message);
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    private sealed class ConfirmAdobePhotosForm : BrandedForm
    {
        internal ConfirmAdobePhotosForm(string title, string action, string message) : base(title)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(16), ColumnCount = 1 };
            Controls.Add(layout);
            layout.Controls.Add(new Label { Text = message, AutoSize = true, MaximumSize = new Size(490, 0) });
            var cancel = ActionButton("キャンセル", "CancelAdobePhotosAction");
            cancel.DialogResult = DialogResult.Cancel;
            var confirm = ActionButton(action, "ConfirmAdobePhotosAction");
            confirm.DialogResult = DialogResult.OK;
            var actions = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0)
            };
            cancel.Margin = new Padding(0, 4, 8, 0);
            actions.Controls.AddRange([cancel, confirm]);
            layout.Controls.Add(actions);
            AcceptButton = CancelButton = cancel;
            ActiveControl = cancel;
        }
    }
}

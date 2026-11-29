using SSCapture.Services;

namespace SSCapture.UI;

internal sealed partial class SettingsForm
{
    private Button CreateConflictToolsButton(TabPage page)
    {
        var adobe = new AdobeExpressPhotos(new AdobePhotosWindows());
        var button = MakeButton("競合ツール対策", "AdobePhotosShortcut");
        button.AutoSize = true;
        button.Location = new Point(0, 4);
        settingTips.SetToolTip(button, "Adobe Express Photosの検出状況、アンインストール、自動インストール拒否設定を開きます。");
        settingTips.SetToolTip(presetShortcutEditor.Controls.Find("ShortcutConflict", true).Single(),
            "同じキーを使うAdobe Express Photosを検出しました。Adobeの設定で撮影ショートカットを確認してください。");
        int check = 0;
        page.VisibleChanged += async (_, _) => { if (page.Visible) await RefreshConflictAsync(); };
        button.Click += async (_, _) =>
        {
            using var dialog = new AdobePhotosForm(adobe);
            dialog.ShowDialog(this);
            await RefreshConflictAsync();
        };
        return button;

        async Task RefreshConflictAsync()
        {
            int request = ++check;
            bool found;
            try { found = (await Task.Run(adobe.Inspect)).Detected; }
            catch (Exception) { found = false; }
            if (!IsDisposed && request == check)
                presetShortcutEditor.SetAdobePhotosDetected(found);
        }
    }
}

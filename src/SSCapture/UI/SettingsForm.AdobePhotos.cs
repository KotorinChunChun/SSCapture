using SSCapture.Services;

namespace SSCapture.UI;

internal sealed partial class SettingsForm
{
    private void AddAdobePhotosShortcutAction(TableLayoutPanel keys)
    {
        var button = MakeButton("Adobe Express Photosとの競合", "AdobePhotosShortcut");
        button.AutoSize = true;
        button.Margin = new Padding(0, 4, 0, 4);
        settingTips.SetToolTip(button, "Adobe Express Photosの導入状況、撮影キーの解除手順、削除と自動導入の設定を開きます。");
        button.Click += (_, _) =>
        {
            using var dialog = new AdobePhotosForm(new AdobeExpressPhotos(new AdobePhotosWindows()));
            dialog.ShowDialog(this);
        };
        keys.Controls.Add(button, 0, 2);
        keys.SetColumnSpan(button, 2);
    }
}

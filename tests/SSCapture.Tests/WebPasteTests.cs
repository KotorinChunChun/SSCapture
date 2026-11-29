using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void WebPasteTests()
    {
        const string id = "MSEdge._crx_abcdefghijklmnopabcdefghijklmnop";
        const string url = "https://example.invalid/chat/one";
        var web = new ExternalApplication { Name = "Web", Launch = ExternalApplicationLaunch.Web,
            WebUrl = url, WebAutoPaste = true, WebPasteControlName = "編集欄" };
        var pwa = web with { Launch = ExternalApplicationLaunch.InstalledWebApp, InstalledWebAppId = id };

        Run("Web自動貼り付けはURL・選択欄・クリップボードが一致する場合だけ1回実行する", () =>
        {
            var correct = new WebPasteFocus(10, 11, url, false, "編集欄", null, "1.2");
            int sent = 0;
            Check(Probe(web, correct), "対象の入力欄への貼り付けを拒否した");
            Equal(1, sent);
            Check(!Probe(web, correct with { DocumentUrl = url + "?other" }), "同じサイトの別ページへ送った");
            Check(!Probe(web, correct with { ControlName = "別の入力欄" }), "別の入力欄へ送った");
            Check(!Probe(web, correct, correct with { RuntimeId = "1.3" }), "フォーカス変更後に貼り付けた");
            Check(!Probe(web, correct, clipboard: 99), "置き換わったクリップボードを貼り付けた");
            Check(!Probe(pwa, correct, activePwa: "Chrome.Other"), "異なるPWAへ貼り付けた");
            Check(Probe(pwa, correct, activePwa: id), "登録したPWAで貼り付けできない");
            Check(Probe(web with { WebPasteControlName = null }, correct with { DocumentFocused = true }), "文書への貼り付けができない");
            Equal(3, sent);

            bool Probe(ExternalApplication app, WebPasteFocus first, WebPasteFocus? next = null, uint clipboard = 7,
                string? activePwa = null)
            {
                int reads = 0;
                return Task.Run(() => WebPaste.TryPasteAsync(app, 7, 1, () => Task.FromResult<WebPasteFocus?>(++reads == 1 ? first : next ?? first),
                    () => (10, 11), _ => true, _ => activePwa, () => clipboard,
                    (window, focus, sequence) => { Equal(10L, window); Equal(11L, focus); Equal(7u, sequence); sent++; return true; },
                    null, TimeSpan.FromMilliseconds(550))).GetAwaiter().GetResult();
            }
        });
        Run("PWAは登録済みWindowsアプリIDで直接起動し手動時はURLを不要とする", () =>
        {
            var manual = pwa with { WebAutoPaste = false, WebUrl = null, WebPasteControlName = null };
            manual.Validate();
            Check(!InstalledWebApps.IsAppId(id + "\\.."), "不正なPWA IDを許可した");
            var info = InstalledWebApps.StartInfo(id, [new(id, "検証用PWA")]);
            Equal("shell:AppsFolder\\" + id, info.FileName);
            Check(info.UseShellExecute, "Windowsから起動しない");
            bool rejected = false;
            try { InstalledWebApps.StartInfo(id, []); }
            catch (IOException) { rejected = true; }
            Check(rejected, "削除済みのPWAを起動した");
        });
    }
}

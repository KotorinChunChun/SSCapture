using SSCapture.Capture;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

// v0.1.15: ショートカットの行ごとの保存、通知の表示先、Windowsキーの表記、ペイントの表示位置。
internal static partial class Program
{
    static void SettingsRowSaveTests()
    {
        Run("ショートカットの保存は選んだ1行だけを保存し、削除はすぐに保存し、適用はまとめて保存する", () =>
        {
            AppSettings persisted = new AppSettings().ApplyDefaults() with
            {
                PresetCaptureShortcuts = [new("Ctrl+F6"), new("Ctrl+F7"), new("Ctrl+F8")], LastRecipeShortcut = ""
            };
            int saves = 0;
            using var form = new SettingsForm(persisted, next => { saves++; persisted = next; return null; }, _ => { }, () => []);
            T Find<T>(string name) where T : Control => (T)form.Controls.Find(name, true).Single();
            void Click(string name) => CaptureCommandClick(form, name);
            Button PageButton(string name) => (Button)Find<Control>("WorkShortcutFooter").Controls.Find(name, true).Single();
            string Keys() => string.Join(",", persisted.PresetCaptureShortcuts!.Select(row => row.Key));
            _ = form.Handle;
            foreach (Control child in Descendants(form)) _ = child.Handle;
            form.ShowPresetShortcuts();
            var grid = Find<DataGridView>("PresetCaptureShortcuts");
            var key = Find<HotkeyEditor>("PresetCaptureShortcut");
            void Select(int row) => grid.CurrentCell = grid.Rows[row].Cells[0];

            // 2行を書き換えてから2行目だけを保存する。1行目の変更は下書きのまま残る。
            Select(0); key.Value = "Ctrl+F1";
            Select(1); key.Value = "Ctrl+F2";
            Click("SavePresetCaptureShortcuts");
            Equal("Ctrl+F6,Ctrl+F2,Ctrl+F8", Keys());
            Equal("Ctrl＋F1", (string?)grid.Rows[0].Cells[0].Value);
            Check(PageButton("ApplyPageSettings").Enabled && PageButton("RevertPageSettings").Enabled, "残った下書きを適用・戻すできない");

            // 追加した行は保存するまで保存済みの一覧に入らず、保存すると末尾に加わる。
            Click("AddPresetCaptureShortcut");
            key.Value = "Ctrl+F9";
            Equal(3, persisted.PresetCaptureShortcuts!.Length);
            Click("SavePresetCaptureShortcuts");
            Equal("Ctrl+F6,Ctrl+F2,Ctrl+F8,Ctrl+F9", Keys());

            // 保存済みの行の削除はすぐに保存し、他の行の下書きは残す。
            Select(2);
            Click("DeletePresetCaptureShortcut");
            Equal("Ctrl+F6,Ctrl+F2,Ctrl+F9", Keys());
            Equal("Ctrl＋F1", (string?)grid.Rows[0].Cells[0].Value);

            // 削除後も行の対応は保たれ、末尾の行の保存はその行だけを書き換える。
            Select(2); key.Value = "Ctrl+F10";
            Click("SavePresetCaptureShortcuts");
            Equal("Ctrl+F6,Ctrl+F2,Ctrl+F10", Keys());

            // 適用は、直前の設定で再撮影と全行の下書きをまとめて保存する。
            Find<HotkeyEditor>("LastRecipeShortcut").Value = "Ctrl+F11";
            Equal("", persisted.LastRecipeShortcut);
            CaptureCommandClick(Find<Control>("WorkShortcutFooter"), "ApplyPageSettings");
            Equal("Ctrl+F1,Ctrl+F2,Ctrl+F10", Keys());
            Equal("Ctrl+F11", persisted.LastRecipeShortcut);
            Check(!PageButton("ApplyPageSettings").Enabled && !PageButton("RevertPageSettings").Enabled, "適用後も下書きが残る");

            // 未保存の追加行の削除は保存しない。
            int before = saves;
            Click("AddPresetCaptureShortcut");
            Click("DeletePresetCaptureShortcut");
            Equal(before, saves);
            Equal(3, grid.Rows.Count);
        });

        Run("通知の表示先は接続中のモニターだけを並べ、未接続の保存値は残す", () =>
        {
            DisplayTarget[] displays =
            [
                new(@"\\.\DISPLAY1", new Rectangle(0, 0, 1920, 1080), true),
                new(@"\\.\DISPLAY3", new Rectangle(1920, 0, 1920, 1080))
            ];
            Equal("Main,Captured,Display1,Display3", string.Join(",", SettingsForm.NotificationDisplayChoices(displays)));
            Equal("Main,Captured", string.Join(",",
                SettingsForm.NotificationDisplayChoices([new(@"\\.\DISPLAY11", Rectangle.Empty), new("other", Rectangle.Empty)])));

            foreach (var (saved, expected) in new[]
            {
                (NotificationDisplay.Main, new[] { "メイン画面", "撮影した画面", "DISPLAY1", "DISPLAY3" }),
                (NotificationDisplay.Display5, new[] { "メイン画面", "撮影した画面", "DISPLAY1", "DISPLAY3", "DISPLAY5（未接続）" })
            })
            {
                AppSettings? applied = null;
                using var form = new SettingsForm(new AppSettings { NotificationDisplay = saved }, next => { applied = next; return null; },
                    _ => { }, () => [], listDisplays: () => displays);
                var combo = (ComboBox)form.Controls.Find("NotificationDisplay", true).Single();
                Equal(string.Join(",", expected), string.Join(",", combo.Items.Cast<object>().Select(item => item.ToString())));
                Equal(saved == NotificationDisplay.Main ? expected[0] : expected[^1], combo.SelectedItem!.ToString());
                combo.SelectedIndex = 3;
                var page = combo.Parent!;
                while (page is not TabPage) page = page.Parent!;
                CaptureCommandClick(page, "ApplyPageSettings");
                Equal(NotificationDisplay.Display3, applied?.NotificationDisplay);
            }
            Equal(NotificationDisplay.Main, new AppSettings().NotificationDisplay);
        });

        Run("Windowsキーは「Windows」と表示する", () =>
        {
            Equal("Windows＋Shift＋S", KeyDisplay.Binding("Win+Shift+S"));
            Equal("Windows", KeyDisplay.Key(System.Windows.Forms.Keys.LWin));
            Check(!KeyDisplay.Binding("Win+Ctrl+Alt+Shift+A").Contains("キー", StringComparison.Ordinal), "「キー」が残る");
        });

        Run("編集で開いたペイントは、メインのモニターの外に出たときだけ大きさを保って移す", () =>
        {
            var work = new Rectangle(0, 0, 1920, 1040);
            Equal<Rectangle?>(null, EditorWindowPlacement.Target(new Rectangle(2000, 100, 800, 600), work, onPrimary: true));
            Equal<Rectangle?>(new Rectangle(560, 220, 800, 600), EditorWindowPlacement.Target(new Rectangle(2000, 100, 800, 600), work, onPrimary: false));
            Equal<Rectangle?>(new Rectangle(0, 0, 1920, 1040), EditorWindowPlacement.Target(new Rectangle(-2600, 0, 2560, 1400), work, onPrimary: false));
            Equal<Rectangle?>(new Rectangle(-1920, 20, 1280, 1000),
                EditorWindowPlacement.Target(new Rectangle(0, 0, 1280, 1000), new Rectangle(-1920, 0, 1280, 1040), onPrimary: false));
            Check(EditorWindowPlacement.IsPaint(EditorExecutable.PaintAlias) && EditorWindowPlacement.IsPaint(EditorExecutable.LegacyPaint),
                "ペイントの実行ファイルを判定できない");
            Check(!EditorWindowPlacement.IsPaint(@"C:\Tools\PPPaint\PPPaint.exe"), "ペイント以外も移す");
        });
    }
}

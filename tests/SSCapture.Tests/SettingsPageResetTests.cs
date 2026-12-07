using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void SettingsPageResetTests()
    {
        AllSettingsResetTests();
        Run("基本と履歴の初期化は各ページの下書きだけを変更し保存で確定する", () =>
        {
            var initial = new AppSettings { GridStepPixels = 27, ShowMagnifier = true, MagnifierDotCount = 16, MagnifierZoom = 8, KeepHistory = true, PersistHistory = true,
                NotificationDurationSeconds = 17, SelectionGuideDisplay = SelectionGuideDisplay.Main, ShowCrosshairGuide = false };
            var saved = new List<AppSettings>();
            using var form = new SettingsForm(initial, next => { saved.Add(next); return null; }, _ => { }, () => []);
            _ = form.Handle;
            var pages = Field<TabControl>(form, "SettingsTabs").TabPages.Cast<TabPage>()
                .Where(page => page.Text is not ("ショートカット" or "バージョン情報")).Concat(Field<TabControl>(form, "ShortcutGroups").TabPages.Cast<TabPage>());
            foreach (TabPage page in pages)
            {
                var reset = page.Controls.Find("ResetSettingsPage", true).Single();
                Equal("初期設定に戻す", reset.Text);
                var actions = reset.Parent!;
                Check((actions.Parent == page || actions.Parent?.Name == "WorkShortcutFooter" && actions.Parent.Parent == page)
                    && ((Button)reset).CausesValidation == false, "初期化が画面内の専用ボタンになっていない");
            }
            CaptureCommandClick(Field<TabControl>(form, "SettingsTabs").TabPages[0], "ResetSettingsPage");
            Equal(0, saved.Count);
            Equal(20m, Field<NumericUpDown>(form, "GridStepPixels").Value);
            Equal(0, Field<ComboBox>(form, "SelectionGuideDisplay").SelectedIndex);
            Check(!Field<CheckBox>(form, "ShowMagnifier").Checked, "拡大鏡が初期値に戻っていない");
            Check(Field<CheckBox>(form, "ShowCrosshairGuide").Checked, "矩形のガイド線が初期値に戻っていない");
            Equal(20, (int)Field<ComboBox>(form, "MagnifierDotCount").SelectedItem!);
            Equal(4m, Field<NumericUpDown>(form, "MagnifierZoom").Value);
            Check(Field<CheckBox>(form, "KeepHistory").Checked, "履歴の設定が変わった");
            Equal(17m, Field<NumericUpDown>(form, "NotificationDurationSeconds").Value);
            var basic = Field<TabControl>(form, "SettingsTabs").TabPages[0];
            var revert = (Button)basic.Controls.Find("RevertPageSettings", true).Single();
            Check(revert.Enabled, "初期化後の戻すが無効");
            CaptureCommandClick(basic, "RevertPageSettings");
            Equal(27m, Field<NumericUpDown>(form, "GridStepPixels").Value);
            Equal(8m, Field<NumericUpDown>(form, "MagnifierZoom").Value);
            Check(Field<CheckBox>(form, "ShowMagnifier").Checked && !revert.Enabled, "保存済みの状態に戻らない");
            Check(!Field<CheckBox>(form, "ShowCrosshairGuide").Checked, "既存のガイド線OFFに戻らない");
            Equal(0, saved.Count);
            CaptureCommandClick(basic, "ResetSettingsPage");

            form.SelectCategory("履歴");
            form.ResetSelectedPage();
            Equal(0, saved.Count);
            Check(!Field<CheckBox>(form, "KeepHistory").Checked && !Field<CheckBox>(form, "PersistHistory").Checked,
                "履歴の設定が初期値に戻っていない");
            ApplySettingsPage(form, "履歴");
            Equal(27, saved.Last().GridStepPixels);
            ApplySettingsPage(form, "基本");
            Check(saved.Last() is { GridStepPixels: 20, KeepHistory: false, PersistHistory: false, NotificationDurationSeconds: 17 }, "下書きの保存に失敗");
        });

        Run("プリセット初期化はキャンセルと保存失敗で保持し成功時だけ一覧へ反映する", () =>
        {
            var defaults = new AppSettings().ApplyDefaults();
            var standardInput = defaults.SavedRegions.Single(region => region.IsDefault);
            var custom = SavedRegion.FromSettings("自作", defaults);
            var initial = defaults with { SavedRegions = [standardInput with { Name = "編集中" }, custom] };
            var saved = new List<AppSettings>();
            bool reject = true;
            using var form = new SettingsForm(initial, next =>
            {
                saved.Add(next);
                return reject ? "検証用の保存エラー" : null;
            }, _ => { }, () => []);
            _ = form.Handle;
            form.SelectCategory("入力プリセット");
            var editor = FindRegionEditor(form);

            form.ResetSelectedPage(() => false);
            Equal(0, saved.Count);
            Equal("編集中", editor.Regions.Single(region => region.Id == standardInput.Id).Name);

            form.ResetSelectedPage(() => true);
            Equal(1, saved.Count);
            Equal("編集中", editor.Regions.Single(region => region.Id == standardInput.Id).Name);
            Check(Field<TextBox>(form, "Status").Text.Contains("検証用の保存エラー", StringComparison.Ordinal), "保存失敗が表示されない");

            reject = false;
            form.ResetSelectedPage(() => true);
            Equal(2, saved.Count);
            var restored = editor.Regions;
            Equal(standardInput.Name, restored.Single(region => region.Id == standardInput.Id).Name);
            Equal(custom.Name, restored.Single(region => region.Id == custom.Id).Name);
        });

        Run("PC作業中の初期化は接続モニターのキーと再撮影キーを同じ下書きで復元する", () =>
        {
            var defaults = new AppSettings().ApplyDefaults();
            var currentRows = new PresetCaptureShortcut[] { new("Ctrl+F11") };
            var customMonitor = PresetSettings.MonitorInput(2) with { Id = "custom-monitor", Name = "作業用", BuiltInKey = null, IncludeCursor = true };
            var detachedMonitor = PresetSettings.MonitorInput(3);
            var initial = defaults with
            {
                PresetCaptureShortcuts = currentRows, LastRecipeShortcut = "Ctrl+F9",
                SavedRegions = [.. defaults.SavedRegions, customMonitor, detachedMonitor],
                CapturePresets = defaults.CapturePresets.Where(preset => preset.BuiltInKey != PresetSettings.InitialFileOutputKey).ToArray()
            };
            ActiveCaptureMonitor[] monitors = [Display(1), Display(2), Display(10)];
            var saves = new List<AppSettings>();
            using var form = new SettingsForm(initial, next => { saves.Add(next); return null; }, _ => { }, () => [],
                listMonitors: () => monitors);
            _ = form.Handle;
            form.SelectCategory("ショートカット");
            var tabs = Field<TabControl>(form, "ShortcutGroups");
            _ = tabs.Handle;
            tabs.SelectedIndex = 0;
            var page = tabs.TabPages[0];
            var shortcuts = Field<DataGridView>(form, "PresetCaptureShortcuts");
            var recipe = Field<HotkeyEditor>(form, "LastRecipeShortcut");

            form.ResetSelectedPage();
            Equal("モニター 1", MonitorKey("Win+Shift+1").Cells[2].Value);
            Equal("作業用", MonitorKey("Win+Shift+2").Cells[2].Value);
            Equal("ファイル保存", MonitorKey("Win+Shift+0").Cells[3].Value);
            Equal(AppSettings.DefaultLastRecipeShortcut, recipe.Value);
            Equal(0, saves.Count);
            CaptureCommandClick(page, "RevertPageSettings");
            Equal(1, shortcuts.Rows.Count);
            Equal("Ctrl+F9", recipe.Value);
            Equal(0, saves.Count);

            form.ResetSelectedPage();
            recipe.Value = "Win+Shift+1";
            CaptureCommandClick(Field<Control>(form, "WorkShortcutFooter"), "ApplyPageSettings");
            Check(Field<TextBox>(form, "Status").Text.Contains("重複", StringComparison.Ordinal), "再撮影キーとの競合を拒否しなかった");
            Equal(0, saves.Count);
            recipe.Value = AppSettings.DefaultLastRecipeShortcut;
            CaptureCommandClick(Field<Control>(form, "WorkShortcutFooter"), "ApplyPageSettings");
            var saved = saves.Single();
            Equal(AppSettings.DefaultLastRecipeShortcut, saved.LastRecipeShortcut);
            Equal(customMonitor, saved.SavedRegions.Single(region => region.Id == customMonitor.Id));
            Check(saved.SavedRegions.Any(region => region.Id == detachedMonitor.Id), "未接続の入力プリセットを消した");
            var file = saved.CapturePresets.Single(preset => preset.BuiltInKey == PresetSettings.InitialFileOutputKey);
            Equal(OutputDestination.File, file.Destination);
            Equal("1,2,10", BoundMonitors(saved));

            monitors = [Display(2)];
            form.ResetSelectedPage();
            CaptureCommandClick(Field<Control>(form, "WorkShortcutFooter"), "ApplyPageSettings");
            Equal("2", BoundMonitors(saves.Last()));
            Equal(saved.SavedRegions.Length, saves.Last().SavedRegions.Length);

            DataGridViewRow MonitorKey(string key) => shortcuts.Rows.Cast<DataGridViewRow>()
                .SingleOrDefault(row => Equals(row.Cells[0].Value, KeyDisplay.Binding(key)))
                ?? throw new InvalidOperationException($"{key} がありません。{Field<TextBox>(form, "Status").Text}");
            static ActiveCaptureMonitor Display(int number) => new(number, $"DISPLAY{number}", $"検証用{number}",
                new Rectangle(number * 1920, 0, 1920, 1080), number == 1);
            static string BoundMonitors(AppSettings settings) => string.Join(",", settings.PresetCaptureShortcuts!
                .Join(settings.SavedRegions.Where(region => region.Monitor is not null),
                    row => row.InputPresetId, region => region.Id, (_, region) => region.Monitor!.Number).Order());
        });

        static T Field<T>(SettingsForm form, string name) where T : Control => (T)form.Controls.Find(name, true).Single();

        static RegionManagerForm FindRegionEditor(SettingsForm form) => Field<TabControl>(form, "SettingsTabs")
            .TabPages.Cast<TabPage>().Single(page => page.Text == "入力プリセット").Controls.Find("PageScroll", false).Single().Controls.OfType<RegionManagerForm>().Single();
    }
}

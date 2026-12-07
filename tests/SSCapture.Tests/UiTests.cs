using SSCapture.Capture;
using SSCapture.Recording;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    static partial void UiTests()
    {
        SettingsPageResetTests();
        SettingsScaleTests();
        SettingsRowSaveTests();
        Run("基本は指定の順序・項目名・ツールチップで、グリッド間隔とガイドを個別に保存する", () =>
        {
            AppSettings? saved = null;
            int openedSettingsFolders = 0;
            using var form = new SettingsForm(new AppSettings { ShowSelectionGuide = true, ShowPointerGuide = true },
                settings => { saved = settings; return null; }, _ => { }, () => [],
                openSettingsDirectory: () => { openedSettingsFolders++; });
            form.Size = form.MinimumSize;
            _ = form.Handle;
            foreach (var control in Descendants(form)) _ = control.Handle;
            LayoutTree(form);
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            var basic = (TableLayoutPanel)tabs.TabPages[0].Controls.Find("BasicSettingsFields", true).Single();
            string[] groups = basic.Controls.Cast<Control>()
                .OfType<Label>()
                .OrderBy(basic.GetRow)
                .Select(control => control.Text)
                .ToArray();
            Check(groups.SequenceEqual(["選択範囲", "位置・寸法の補正", "操作ガイド", "起動権限", "自動起動"]), "基本のグループ順が異なる");
            Check(basic.Controls.Find("DefaultInputSummary", true).Length == 0 &&
                basic.Controls.Find("DefaultOutputSummary", true).Length == 0, "基本に既定プリセットの概要が残っている");

            CheckBox Box(string name) => (CheckBox)form.Controls.Find(name, true).Single();
            Equal("開始したモニター内で選択する", Box("LimitToStartingMonitor").Text);
            Equal("選択中モニターの背景を暗くする", Box("DimCaptureBackground").Text);
            var grid = Box("GridEnabled");
            Equal("グリッドスナップを既定でON", grid.Text);
            var step = (NumericUpDown)form.Controls.Find("GridStepPixels", true).Single();
            var distance = (NumericUpDown)form.Controls.Find("SnapDistancePixels", true).Single();
            var precision = (TableLayoutPanel)step.Parent!;
            Equal(precision.GetRow(grid) + 1, precision.GetRow(step));
            Equal(precision.GetRow(step) + 1, precision.GetRow(distance));
            Equal("グリッド間隔（px）", precision.GetControlFromPosition(0, precision.GetRow(step))!.Text);
            Equal("ウィンドウスナップ距離（px）", precision.GetControlFromPosition(0, precision.GetRow(distance))!.Text);
            Check(!grid.Checked && step.Enabled, "既定OFFでグリッド間隔が編集できない");
            var screenGuide = Box("ShowSelectionGuide");
            var pointerGuide = Box("ShowPointerGuide");
            var crosshair = Box("ShowCrosshairGuide");
            Check(crosshair.Checked, "全画面ガイド線が初期OFF");
            var magnifier = Box("ShowMagnifier");
            var dots = (ComboBox)form.Controls.Find("MagnifierDotCount", true).Single();
            var zoom = (NumericUpDown)form.Controls.Find("MagnifierZoom", true).Single();
            Equal(20, (int)dots.SelectedItem!);
            Equal(4m, zoom.Value);
            Check(dots.Items.Cast<int>().SequenceEqual(Enumerable.Range(1, 16).Select(value => value * 2)),
                "拡大鏡のドット数に奇数が含まれる");
            Check(dots.Top >= magnifier.Bottom && zoom.Top >= dots.Bottom && zoom.Parent!.ClientRectangle.Contains(zoom.Bounds),
                $"拡大鏡の表示設定が収まらない: 表示={magnifier.Bounds} ドット数={dots.Bounds} 倍率={zoom.Bounds} 操作ガイド={zoom.Parent!.ClientRectangle}");
            dots.SelectedItem = 18;
            zoom.Value = 7;
            var display = (ComboBox)form.Controls.Find("SelectionGuideDisplay", true).Single();
            Equal(0, display.SelectedIndex);
            Point OnForm(Control control) => form.PointToClient(control.Parent!.PointToScreen(control.Location));
            Equal(OnForm(step).X, OnForm(dots).X);
            Equal(OnForm(step).X, OnForm(zoom).X);
            Equal(OnForm(step).X, OnForm(display).X);
            Equal(OnForm(grid).X, OnForm(screenGuide).X);
            Equal(OnForm(grid).X, OnForm(Box("StartWithWindows")).X);
            Equal(OnForm(grid).X, OnForm(Box("RunAsAdministrator")).X);
            Check(form.Controls.Find("ApplyStartup", true).Length == 0, "自動起動の専用ボタンが残っている");
            display.SelectedIndex = 1;
            Equal(screenGuide.Left, pointerGuide.Left);
            Equal(pointerGuide.Left, magnifier.Left);
            Check(screenGuide.Bottom <= pointerGuide.Top && pointerGuide.Bottom <= crosshair.Top
                && crosshair.Bottom <= magnifier.Top && magnifier.Bottom <= magnifier.Parent!.ClientSize.Height,
                "操作ガイドの項目が縦に収まらない");
            Equal("画面右下に操作ガイドを表示する", screenGuide.Text);
            Equal("ポインタ横に操作ガイドを表示する", pointerGuide.Text);
            using var tooltip = new ToolTip();
            SettingsHelp.Apply(form, tooltip);
            string Tip(Control control) => tooltip.GetToolTip(control) ?? "";
            var startup = form.Controls.Find("StartupSettings", true).Single();
            var startupCheckBox = Box("StartWithWindows");
            Equal(Tip(startupCheckBox), Tip(basic.GetControlFromPosition(0, basic.GetRow(startup))!));
            Check(Tip(startupCheckBox).Contains("初期設定はOFF", StringComparison.Ordinal) &&
                string.IsNullOrEmpty(Tip(startup)) &&
                Descendants(startup).Where(control => control != startupCheckBox).All(control => string.IsNullOrEmpty(Tip(control))),
                "自動起動のツールチップが親画面や状態表示と重複している");
            var importButton = form.Controls.Find("ImportSettings", true).Single();
            var settingsFolderButton = (Button)form.Controls.Find("OpenSettingsFolder", true).Single();
            Check(importButton.Parent == settingsFolderButton.Parent &&
                importButton.Parent!.Controls.GetChildIndex(importButton) + 1 ==
                importButton.Parent.Controls.GetChildIndex(settingsFolderButton) &&
                settingsFolderButton.Enabled &&
                settingsFolderButton.Parent!.ClientRectangle.Contains(settingsFolderButton.Bounds),
                "設定フォルダのボタンがインポートの直後に収まっていない");
            RecordingClick(settingsFolderButton);
            Equal(1, openedSettingsFolders);
            var resetButton = form.Controls.Find("ResetAllSettings", true).Single();
            Check(resetButton.Parent!.ClientRectangle.Contains(resetButton.Bounds), "初期化ボタンが収まらない");
            Check(Tip(dots).Contains("20×20ドット", StringComparison.Ordinal) && Tip(zoom).Contains("既定は4倍", StringComparison.Ordinal),
                "拡大鏡の初期値がツールチップにない");
            Check(Tip(Box("RunAsAdministrator")).Contains("管理者権限で動いているアプリを操作中にも撮影ショートカット", StringComparison.Ordinal),
                "管理者実行の用途がツールチップにない");
            Check(Tip(Box("LimitToStartingMonitor")).Contains("既定はShift", StringComparison.Ordinal), "モニター移動の案内がない");
            Check(Tip(Box("DimCaptureBackground")).Contains("ウィンドウ選択中も", StringComparison.Ordinal), "暗転OFFの案内がない");
            Check(Tip(step).Contains("10px単位", StringComparison.Ordinal) && Tip(distance).Contains("端・角", StringComparison.Ordinal),
                "グリッド間隔またはウィンドウスナップ距離の説明がない");
            screenGuide.Checked = false;
            crosshair.Checked = false;
            step.Value = 10;
            ApplySettingsPage(form, "基本");
            Check(saved is { ShowSelectionGuide: false, ShowPointerGuide: true, ShowCrosshairGuide: false, Grid20: false, GridStepPixels: 10,
                SelectionGuideDisplay: SelectionGuideDisplay.Main, MagnifierDotCount: 18, MagnifierZoom: 7 }, "ガイド、表示先、グリッド間隔または拡大鏡が保存されない");
            screenGuide.Checked = true;
            pointerGuide.Checked = false;
            ApplySettingsPage(form, "基本");
            Check(saved is { ShowSelectionGuide: true, ShowPointerGuide: false }, "ポインタ横だけOFFにできない");
        });
        Run("適用は必要なページだけにあり変更と適用結果に応じて有効になる", () =>
        {
            var saved = new List<AppSettings>();
            var initial = new AppSettings();
            bool reject = false;
            using var form = new SettingsForm(initial, next =>
            {
                if (reject) return "適用を拒否した";
                saved.Add(next);
                return null;
            }, _ => { }, () => []);
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            var close = form.Controls.Find("CloseSettings", true).Single();
            Equal(1, close.Parent!.Controls.Count);
            foreach (string category in new[] { "入力プリセット", "外部アプリ", "コマンド生成" })
                Check(tabs.TabPages.Cast<TabPage>().Single(page => page.Text == category).Controls.Find("ApplyPageSettings", true).Length == 0,
                    category + "に適用がある");

            var basic = SettingsApplyButton(form, "基本");
            var notice = SettingsApplyButton(form, "通知");
            var before = SettingsApplyButton(form, "ショートカット", "1点目");
            var drag = SettingsApplyButton(form, "ショートカット", "2点目");
            Check(new[] { basic, notice, before, drag }.All(button => button.Text == "適用" && !button.Enabled),
                "未変更なのに適用できる");
            var dim = (CheckBox)form.Controls.Find("DimCaptureBackground", true).Single();
            var duration = (NumericUpDown)form.Controls.Find("NotificationDurationSeconds", true).Single();
            dim.Checked = !initial.DimCaptureBackground;
            duration.Text = "19";
            Check(basic.Enabled && notice.Enabled, "編集中のチェックまたは秒数で適用が有効にならない");
            ApplySettingsPage(form, "通知");
            Check(basic.Enabled && !notice.Enabled, "通知の適用で基本の下書きまで確定した");
            Equal(19, saved.Single().NotificationDurationSeconds);
            Equal(initial.DimCaptureBackground, saved.Single().DimCaptureBackground);
            dim.Checked = initial.DimCaptureBackground;
            Check(!basic.Enabled, "変更を戻した後も適用できる");
            dim.Checked = !initial.DimCaptureBackground;
            reject = true;
            ApplySettingsPage(form, "基本");
            Check(basic.Enabled, "失敗後に再適用できない");
            Equal(1, saved.Count);
            reject = false;
            ApplySettingsPage(form, "基本");
            Check(!basic.Enabled, "適用後も有効のまま");
            Equal(!initial.DimCaptureBackground, saved.Last().DimCaptureBackground);
        });
        Run("保存先は保存・OCRの選択中プリセットにだけ連動して開く", () =>
        {
            string? opened = null;
            using var form = new SettingsForm(new AppSettings(), _ => null, path => opened = path, () => []);
            var folder = (Button)form.Controls.Find("OpenFolder", true).Single();
            var sections = (TabControl)form.Controls.Find("OutputPresetSections", true).Single();
            var naming = sections.TabPages.Cast<TabPage>().Single(page => page.Text == "保存・OCR");
            Check(naming.Contains(folder), "保存先ボタンが保存・OCRにない");
            Check(!folder.Enabled, "クリップボードのみでも保存先を開ける");
            var list = (ListBox)form.Controls.Find("CapturePresetList", true).Single();
            list.SelectedItem = list.Items.Cast<CapturePreset>().First(preset => !preset.IsDefault && preset.Destination.HasFlag(OutputDestination.File));
            var field = (TextBox)form.Controls.Find("SaveDirectory", true).Single();
            field.Text = "relative";
            Check(!folder.Enabled, "相対パスで保存先が有効");
            field.Text = @"C:\検証\選択したプリセット";
            Check(folder.Enabled, "保存先を指定しても開けない");
            RecordingClick(folder);
            Equal(field.Text, opened);
            list.SelectedIndex = 0;
            Check(!folder.Enabled, "別のプリセットに移っても保存先が有効");
        });
        Run("設定の結果は発生時刻を保持し60秒で消え新しい結果で期限を更新", () =>
        {
            var clock = new DateTimeOffset(2026, 10, 10, 21, 0, 0, TimeSpan.FromHours(9));
            using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => [], now: () => clock);
            var result = (TextBox)form.Controls.Find("Status", true).Single();
            var timer = (System.Windows.Forms.Timer)typeof(SettingsForm).GetField("statusTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(form)!;
            void Tick() => typeof(System.Windows.Forms.Timer).GetMethod("OnTick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(timer, [EventArgs.Empty]);
            form.SetStatus("コピーしました。\n保存しました: C:\\Captures\\結果.png");
            string original = result.Text;
            Check(original.StartsWith(clock.ToLocalTime().ToString("HH:mm:ss"), StringComparison.Ordinal), "発生時刻がない");
            Check(original.Contains("コピーしました。\r\n保存しました:", StringComparison.Ordinal), "改行や本文が失われた");
            clock = clock.AddMilliseconds(59999); Tick(); Equal(original, result.Text);
            clock = clock.AddMilliseconds(1); Tick(); Equal("", result.Text); Check(!timer.Enabled, "期限切れ後もタイマーが有効");
            form.SetStatus("保存できませんでした。", true);
            Check(result.ForeColor.R > result.ForeColor.G, "エラーの色を失った");
            clock = clock.AddSeconds(40);
            form.SetStatus("新しいコピー結果");
            clock = clock.AddSeconds(20); Tick(); Check(result.Text.Contains("新しいコピー結果", StringComparison.Ordinal), "古い期限で新結果を消した");
            clock = clock.AddSeconds(40); Tick(); Equal("", result.Text);
            form.SetStatus("終了時の破棄確認");
            form.Dispose(); Check(!timer.Enabled, "フォーム破棄後もタイマーが有効");
        });
        Run("設定を開き直しても結果の時刻と残り時間を延長しない", () =>
        {
            var occurredAt = new DateTimeOffset(2026, 10, 10, 21, 0, 0, TimeSpan.FromHours(9));
            var stored = new StatusMessage("保存しました: C:\\Captures\\結果.png", true, occurredAt);
            var clock = occurredAt.AddSeconds(30);
            using var reopened = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => [], now: () => clock);
            reopened.SetStatus(stored);
            var result = (TextBox)reopened.Controls.Find("Status", true).Single();
            Equal(stored.DisplayText, result.Text);
            clock = occurredAt.AddMinutes(1);
            reopened.SetStatus(stored); Equal("", result.Text);
            using var later = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => [], now: () => clock);
            later.SetStatus(stored); Equal("", later.Controls.Find("Status", true).Single().Text);
        });
        Run("設定の長い複数行結果は省略せずボタンと重ならない", () =>
        {
            using var form = NewSettings();
            string longPath = "C:\\Captures\\" + string.Concat(Enumerable.Repeat("長い保存フォルダ\\", 30)) + "結果.png";
            string text = "コピーしました。\n保存しました: " + longPath + "\n外部アプリへ送りました。";
            form.SetStatus(text);
            form.Size = form.MinimumSize;
            _ = form.Handle; foreach (var control in Descendants(form)) _ = control.Handle; LayoutTree(form);
            var result = (TextBox)form.Controls.Find("Status", true).Single();
            Check(result.Multiline && result.ReadOnly && result.WordWrap && result.ScrollBars == ScrollBars.Vertical, "長文を読める設定でない");
            Check(result.Text.EndsWith(text.ReplaceLineEndings("\r\n"), StringComparison.Ordinal), "本文が省略された");
            Check(result.Width >= 1000 && result.Height >= result.Font.Height * 3, "結果表示の領域不足");
            Check(result.Parent!.ClientRectangle.Contains(result.Bounds), "結果が親領域外");
            var closeButton = form.Controls.Find("CloseSettings", true).Single();
            Check(result.Bottom <= closeButton.Parent!.Top, "結果とボタンが重なる");
            Check(result.SelectionStart == 0, "新しい結果の先頭が見えない");
            var originalSize = result.Size;
            result.Dock = DockStyle.None; result.Size = new Size(240, 20); LayoutTree(form);
            Check(result.Width < 1000 && result.Height < result.Font.Height * 3, "表示領域の断線を検出できない");
            result.Dock = DockStyle.Fill; LayoutTree(form); Equal(originalSize, result.Size);
        });
        Run("通知の画面と位置・整数秒数・効果音を独立して保存できる", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings { NotificationDisplay = NotificationDisplay.Display10,
                NotificationDurationSeconds = 12, PlayCaptureSound = false }, value => { saved = value; return null; }, _ => { }, () => [],
                listDisplays: () => Enumerable.Range(1, 10).Select(n => new DisplayTarget($@"\\.\DISPLAY{n}", new Rectangle(1920 * (n - 1), 0, 1920, 1080))).ToArray());
            var display = (ComboBox)form.Controls.Find("NotificationDisplay", true).Single();
            var corner = (ComboBox)form.Controls.Find("NotificationCorner", true).Single();
            var duration = (NumericUpDown)form.Controls.Find("NotificationDurationSeconds", true).Single();
            Equal((int)NotificationDisplay.Display10, display.SelectedIndex);
            Equal(12m, duration.Value);
            Equal(0m, duration.Minimum); Equal(3600m, duration.Maximum); Equal(0, duration.DecimalPlaces); Equal(1m, duration.Increment);
            Equal(12, display.Items.Count);
            Equal("メイン画面", display.Items[0]!.ToString()); Equal("撮影した画面", display.Items[1]!.ToString());
            Equal("DISPLAY1", display.Items[2]!.ToString()); Equal("DISPLAY10", display.Items[11]!.ToString());
            Equal(0, form.Controls.Find("ShowCaptureNotification", true).Length);
            duration.Value = 0;
            display.SelectedIndex = (int)NotificationDisplay.Main;
            ((CheckBox)form.Controls.Find("PlayCaptureSound", true).Single()).Checked = true;
            corner.SelectedIndex = (int)NotificationCorner.BottomLeft;
            ApplySettingsPage(form, "通知");
            Check(saved is not null && !saved.ShowCaptureNotification && saved.PlayCaptureSound, "表示と音が独立して保存されない");
            Equal(NotificationCorner.BottomLeft, saved!.NotificationCorner);
            Equal(NotificationDisplay.Main, saved.NotificationDisplay); Equal(0, saved.NotificationDurationSeconds);
            duration.Value = 3600;
            ((CheckBox)form.Controls.Find("PlayCaptureSound", true).Single()).Checked = false;
            foreach (var target in Enum.GetValues<NotificationDisplay>())
            {
                display.SelectedIndex = (int)target;
                ApplySettingsPage(form, "通知");
                Equal(target, saved.NotificationDisplay); Equal(3600, saved.NotificationDurationSeconds);
                Check(saved.ShowCaptureNotification && !saved.PlayCaptureSound, "表示ON・音OFFを保持できない");
            }
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "通知");
            form.Size = form.MinimumSize;
            _ = form.Handle; foreach (var child in Descendants(form)) _ = child.Handle; LayoutTree(form);
            var notificationLayout = (TableLayoutPanel)display.Parent!;
            Equal(0, notificationLayout.GetRow(display)); Equal(1, notificationLayout.GetRow(corner));
            Equal(2, notificationLayout.GetRow(duration.Parent!));
            foreach (string name in new[] { "NotificationDisplay", "NotificationCorner", "NotificationDurationSeconds", "NotificationDurationUnit", "PlayCaptureSound" })
            {
                var control = form.Controls.Find(name, true).Single();
                Check(control.Parent!.ClientRectangle.Contains(control.Bounds), name + " が親領域外");
                Check(control.Height >= 20, name + " の領域不足");
            }
            var info = form.Controls.Find("NotificationInfo", true).Single();
            Check(info.Parent!.ClientRectangle.Contains(info.Bounds), "通知の制限表示が領域外");
            var measured = TextRenderer.MeasureText(info.Text, info.Font, new Size(info.Width, int.MaxValue), TextFormatFlags.WordBreak);
            Check(measured.Height <= info.Height, "通知の制限表示が切れる");
        });
        Run("固定ピクセル・基点・カーソル・履歴・再撮影キーの設定を保存", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings { FixedCaptureAnchor = CaptureAnchor.TopRight }, value => { saved = value; return null; }, _ => { }, () => []);
            ((NumericUpDown)form.Controls.Find("FixedWidth", true).Single()).Value = 321;
            ((NumericUpDown)form.Controls.Find("FixedHeight", true).Single()).Value = 123;
            var anchor = (ComboBox)form.Controls.Find("FixedCaptureAnchor", true).Single();
            Equal((int)CaptureAnchor.TopRight, anchor.SelectedIndex);
            Check(anchor.Items.Cast<object>().Select(item => item.ToString()).SequenceEqual(new[] { "左上", "右上", "右下", "左下", "中心" }), "四隅・中心の選択肢");
            anchor.SelectedIndex = (int)CaptureAnchor.BottomRight;
            ((CheckBox)form.Controls.Find("IncludeCursor", true).Single()).Checked = true;
            ((CheckBox)form.Controls.Find("KeepHistory", true).Single()).Checked = false;
            ((HotkeyEditor)form.Controls.Find("LastRecipeShortcut", true).Single()).Value = "Ctrl+F11";
            ApplySettingsPage(form, "履歴");
            CaptureCommandClick(form.Controls.Find("WorkShortcutFooter", true).Single(), "ApplyPageSettings");
            Check(saved is not null, "設定未保存"); Equal(321, saved!.FixedWidth); Equal(123, saved.FixedHeight);
            Check(saved.IncludeCursor && !saved.KeepHistory, "チェック項目が反映されない");
            Equal(CaptureAnchor.BottomRight, saved.FixedCaptureAnchor);
            Equal("Ctrl+F11", saved.LastRecipeShortcut);
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "入力プリセット");
            form.Size = form.MinimumSize;
            _ = form.Handle; foreach (var child in Descendants(form)) _ = child.Handle; LayoutTree(form);
            foreach (string name in new[] { "FixedWidth", "FixedHeight", "FixedCaptureAnchor", "IncludeCursor", "LimitToStartingMonitor", "DimCaptureBackground" })
            {
                var control = form.Controls.Find(name, true).Single();
                Check(control.Parent!.ClientRectangle.Contains(control.Bounds), name + " が親領域外");
            }
            Equal(7, ((TableLayoutPanel)anchor.Parent!).RowCount);
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "履歴"); LayoutTree(form);
            foreach (string name in new[] { "KeepHistory", "OpenHistory" })
            { var field = form.Controls.Find(name, true).Single(); Check(field.Parent!.ClientRectangle.Contains(field.Bounds), name + "が履歴区分に収まらない"); }
        });
        Run("設定・OCRは閉じるだけで未完了ウィンドウを再利用", () =>
        {
            using var settings = NewSettings();
            using var bitmap = new Bitmap(4, 4);
            using var ocr = new OcrNameForm(bitmap, new AppSettings(), CaptureIntent.Screenshot, DateTimeOffset.Now);
            foreach (Form window in new Form[] { settings, ocr })
                Check(window.ControlBox && !window.MinimizeBox && window.MaximizeBox == (window is SettingsForm), "タイトルバーのボタン不正");
            int shown = 0;
            Check(WindowVisibility.RestorePending(ocr, window => { Check(ReferenceEquals(window, ocr), "既存窓でない"); shown++; }), "新規処理を拒否しない");
            Check(WindowVisibility.RestorePending(ocr, _ => shown++), "再押下でも拒否");
            Equal(2, shown);
            ocr.Dispose();
            Check(!WindowVisibility.RestorePending(ocr, _ => shown++), "終了済み窓を再表示");
            Check(!WindowVisibility.RestorePending(null), "未処理なしで拒否");
        });
        Run("ショートカットはPC作業中と撮影の2段階を分けて保存する", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings
            {
                CaptureKeys = new CaptureKeyMap(Win: CaptureKeyAction.CrossMonitor, ShiftWin: CaptureKeyAction.Snap)
            }, value => { saved = value; return null; }, _ => { }, () => []);
            var groups = (TabControl)form.Controls.Find("ShortcutGroups", true).Single();
            Check(groups.TabPages.Cast<TabPage>().Select(page => page.Text).SequenceEqual(
                ["PC作業中", "1点目", "2点目"]), "ショートカットの分類が不正");
            var pc = groups.TabPages[0];
            Check(Descendants(pc).OfType<HotkeyEditor>().Select(editor => editor.Name).ToHashSet().SetEquals(
                ["LastRecipeShortcut", "PresetCaptureShortcut"]),
                "PC作業中のショートカット欄が不正");
            var recipeKey = pc.Controls.Find("LastRecipeShortcut", true).Single();
            Equal(0, ((TableLayoutPanel)recipeKey.Parent!).GetRow(recipeKey));
            Check(!Descendants(pc).Any(control => control.Name.StartsWith("CaptureMouse", StringComparison.Ordinal)), "PC作業中にクリック欄がある");

            CaptureModifiers[] modifiers = [CaptureModifiers.Ctrl, CaptureModifiers.Shift, CaptureModifiers.Alt, CaptureModifiers.Win];
            for (int group = 1; group <= 2; group++)
            {
                var page = groups.TabPages[group];
                string prefix = group == 1 ? "CaptureBeforeKeys" : "CaptureKeys";
                var grid = (TableLayoutPanel)page.Controls.Find(prefix + "Grid", true).Single();
                var description = (Label)page.Controls.Find("ShortcutStageDescription", true).Single();
                Check(description.Text.Contains("1点目") && description.Dock == DockStyle.Top, "操作段階の説明がない");
                for (int row = 0; row < modifiers.Length; row++)
                {
                    Equal(CaptureKeyMap.Label(modifiers[row]), grid.GetControlFromPosition(0, row + 1)!.Text);
                    Equal(CaptureKeyMap.Label(modifiers[row]), grid.GetControlFromPosition(row + 1, 0)!.Text);
                    for (int column = 0; column < modifiers.Length; column++)
                    {
                        var combo = (ComboBox)grid.GetControlFromPosition(column + 1, row + 1)!;
                        var keys = modifiers[row] | modifiers[column];
                        Equal(CaptureKeyMap.Label(keys), combo.AccessibleName);
                        Equal(column >= row, combo.Enabled);
                    }
                }
                Equal(group == 2, page.Controls.Find("CaptureKeysSpace", true).Length == 1);
                Equal(group == 1 ? 4 : 3, Descendants(page).OfType<ComboBox>().Count(combo => combo.Name.StartsWith("CaptureMouse", StringComparison.Ordinal)));
            }

            ComboBox Choice(string name) => (ComboBox)groups.Controls.Find(name, true).Single();
            Equal("ウィンドウ撮影／プッシュ", Choice("CaptureBeforeKeys8").Text);
            Equal("コントロール選択／プッシュ", Choice("CaptureBeforeKeys1").Text);
            Check(groups.Controls.Find("ControlActivation", true).Length == 0 && groups.Controls.Find("WindowActivation", true).Length == 0,
                "独立した切り替え欄が残っている");
            foreach (string item in new[] { "コントロール選択／プッシュ", "コントロール選択／トグル", "ウィンドウ撮影／プッシュ", "ウィンドウ撮影／トグル" })
                Check(Choice("CaptureBeforeKeys9").Items.Cast<object>().Any(choice => choice.ToString() == item), "組み合わせの候補がない " + item);
            var control = Choice("CaptureBeforeKeys1");
            control.SelectedIndex = control.Items.Cast<object>().ToList().FindIndex(item => item.ToString() == "コントロール選択／トグル");
            Equal("ウィンドウスナップ", Choice("CaptureBeforeKeys4").Text);
            Check(Choice("CaptureKeys4").Items.Cast<object>().Any(item => item.ToString() == "一時グリッドスナップ"),
                "2点目にグリッドを割り当てられない");
            Equal("別モニターへの移動を許可", Choice("CaptureKeys8").Text);
            Check(!Choice("CaptureKeys9").Items.Cast<object>().Any(item => item.ToString()!.StartsWith("ウィンドウ撮影", StringComparison.Ordinal)),
                "ドラッグ中にウィンドウ撮影の選択肢がある");
            Check(!Choice("CaptureBeforeKeys9").Items.Cast<object>().Any(item => item.ToString() is "高さだけ変更" or "幅だけ変更"),
                "1点目にドラッグの寸法固定がある");
            var beforeMirror = Choice("CaptureBeforeKeys5Mirror");
            var beforePrimary = Choice("CaptureBeforeKeys5");
            beforePrimary.SelectedIndex = beforePrimary.Items.Cast<object>().ToList().FindIndex(item => item.ToString() == "基点切替（固定サイズ）");
            Equal(beforeMirror.SelectedIndex, Choice("CaptureBeforeKeys5").SelectedIndex);
            Equal("なし", Choice("CaptureKeys5").Text);

            Equal("選択を開始／確定", Choice("CaptureMouseBeforeLeft").Text);
            var singleClick = Choice("CaptureMouseUnmodifiedLeftClick");
            Equal("ポインタ下のウィンドウ", singleClick.Text);
            Check(singleClick.Items.Cast<object>().Select(item => item.ToString()).SequenceEqual(
                ["ポインタ下のウィンドウ", "ポインタ下のモニター", "ポインタ下のコントロール", "なし"]), "左単押しの選択肢が不一致");
            singleClick.SelectedIndex = 2;
            Equal("撮影メニューを開く", Choice("CaptureMouseBeforeRight").Text);
            Equal(CaptureMouseMap.MagnifierLabel, Choice("CaptureMouseBeforeMiddle").Text);
            var dragLeft = Choice("CaptureMouseDragLeft");
            var dragMiddle = Choice("CaptureMouseDragMiddle");
            Check(!dragLeft.Enabled && dragMiddle.Enabled, "ドラッグ中のクリック欄の有効状態が不正");
            using var tips = new ToolTip();
            SettingsHelp.Apply(form, tips);
            Check(tips.GetToolTip(form.Controls.Find("CaptureMouseDragLeftLabel", true).Single())?.Contains("左ボタン") == true, "無効な理由がない");
            Equal(Choice("CaptureMouseBeforeLeft").Items.Count, Choice("CaptureMouseBeforeMiddle").Items.Count);
            Equal(Choice("CaptureMouseDragRight").Items.Count, dragMiddle.Items.Count);
            Equal("使用不可", dragLeft.Text);
            Equal(CaptureMouseMap.MagnifierLabel, dragMiddle.Text);
            Equal("ドラッグを中止", Choice("CaptureMouseDragRight").Text);
            Choice("CaptureMouseBeforeLeft").SelectedIndex = 0;
            Check(!singleClick.Enabled, "左クリックで選択しない設定でも左単押しが有効");
            Choice("CaptureMouseBeforeRight").SelectedIndex = 0;
            Choice("CaptureMouseBeforeMiddle").SelectedIndex = 3;
            Equal("ポインタ下のモニターを撮影", Choice("CaptureMouseBeforeMiddle").Text);
            Choice("CaptureMouseDragRight").SelectedIndex = 0;
            var space = Choice("CaptureKeysSpace");
            Check(space.Items.Cast<object>().Select(item => item.ToString()).SequenceEqual(["なし", "対角移動", "四方移動", "四方と中心"]), "Spaceの設定候補が足りない");
            space.SelectedIndex = 0;

            ApplySettingsPage(form, "ショートカット", "1点目");
            ApplySettingsPage(form, "ショートカット", "2点目");
            Check(saved is not null, "ショートカット設定が保存されない");
            Equal(CaptureKeyMap.BeforeDefaults with { Ctrl = CaptureKeyAction.SelectControlToggle, CtrlAlt = CaptureKeyAction.SwitchAnchor }, saved!.CaptureBeforeKeys);
            Equal(new CaptureKeyMap(Win: CaptureKeyAction.CrossMonitor, ShiftWin: CaptureKeyAction.Snap), saved.CaptureKeys);
            Equal(new CaptureMouseMap(CaptureClickAction.None, CaptureClickAction.None, CaptureClickAction.Desktop, CaptureClickAction.None,
                CaptureClickAction.ToggleMagnifier, CaptureSingleClickAction.Control), saved.CaptureMouse);
        });
        Run("バージョン情報は実行版・更新日・作者・概要と使い方・更新・報告への入口を表示する", () =>
        {
            using var form = NewSettings();
            form.SelectCategory("バージョン情報");
            Equal("バージョン情報", form.SelectedCategory);
            var version = (Label)form.Controls.Find("ProductVersion", true).Single();
            Equal(WindowTitle.Create() + " (beta)", version.Text);
            string updatedOn = form.Controls.Find("ProductUpdatedOn", true).Single().Text;
            Check(DateOnly.TryParseExact(updatedOn, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _), "更新日が埋め込まれていない");
            Equal("ことりちゅん", form.Controls.Find("ProductAuthor", true).Single().Text);
            Equal("本ツールは、高機能な汎用スクリーンショット撮影ソフトです", form.Controls.Find("ProductSummary", true).Single().Text);
            var readme = (LinkLabel)form.Controls.Find("GitHubReadme", true).Single();
            Equal("使い方", readme.Text);
            Equal("https://github.com/KotorinChunChun/SSCapture#readme", (string)readme.Links[0].LinkData!);
            var releases = (Button)form.Controls.Find("GitHubReleases", true).Single();
            Equal("アップデート情報", releases.Text);
            Equal("https://github.com/KotorinChunChun/SSCapture/releases", (string)releases.Tag!);
            var issues = (Button)form.Controls.Find("GitHubIssues", true).Single();
            Equal("不具合を報告", issues.Text);
            Equal("https://github.com/KotorinChunChun/SSCapture/issues", (string)issues.Tag!);
            var page = Ancestors(version).OfType<TabPage>().First();
            Check(!Descendants(page).Any(control => control.Name == "ResetSettingsPage" || control.Text is "ライセンス" or "MIT"),
                "情報ページに初期化ボタンまたはライセンス欄がある");
        });
        Run("版の表示は4つ目が0なら3つの数字、修正版なら4つの数字で、タイトルはtool.jsonの版と一致する", () =>
        {
            Equal("0.1.14", AppVersion.Display(new Version(0, 1, 14, 0)));
            Equal("0.1.14", AppVersion.Display(new Version(0, 1, 14)));
            Equal("0.1.14.1", AppVersion.Display(new Version(0, 1, 14, 1)));
            string? definition = null;
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                for (var directory = new DirectoryInfo(start); directory is not null && definition is null; directory = directory.Parent)
                    if (File.Exists(Path.Combine(directory.FullName, "tool.json")) && File.Exists(Path.Combine(directory.FullName, "src", "SSCapture", "SSCapture.csproj")))
                        definition = Path.Combine(directory.FullName, "tool.json");
            Check(definition is not null, "tool.json が見つからない");
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(definition!));
            string version = json.RootElement.GetProperty("version").GetString()!;
            Equal(version, AppVersion.Current);
            Equal("SSCapture - ver " + version, WindowTitle.Create());
        });
        Run("設定タブの入力欄とボタンが表示領域に収まる", () =>
        {
            using var form = NewSettings();
            Equal(WindowTitle.Create("設定"), form.Text);
            // トップレベルの窓はWindowsが実行中の画面の大きさまでに縮めるため、子ウィンドウにして画面の大きさに左右されずに寸法を決める。
            form.TopLevel = false;
            form.Size = form.MinimumSize;
            _ = form.Handle;
            foreach (Control child in Descendants(form)) _ = child.Handle;
            LayoutTree(form);
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            var categories = (ListBox)form.Controls.Find("SettingsCategories", true).Single();
            Equal(tabs.TabCount, categories.Items.Count);
            Check(categories.Parent!.ClientRectangle.Contains(categories.Bounds), "分類一覧が領域外");
            Check(!Descendants(form).OfType<Label>().Any(label => label.Name != "ProductVersion" && label.Text.Contains("SSCapture", StringComparison.Ordinal)),
                "設定ページにアプリ名見出しが残っている");
            Equal(0, ((TableLayoutPanel)tabs.Parent!).GetRow(tabs));
            // 設計時の最小（中身1200×800）ではスクロールせずに収まり、1280×720の画面の作業領域（1280×672）では項目を押しつぶさずにページをスクロールする。
            bool low = false;
            foreach (bool lowScreen in new[] { false, true })
            {
            low = lowScreen;
            if (low) form.Size = new Size(1280, 672); else form.ClientSize = new Size(1200, 800);
            Equal(low ? new Size(1280, 672) : new Size(1200, 800), low ? form.Size : form.ClientSize);
            foreach (TabPage page in tabs.TabPages)
            {
                tabs.SelectedTab = page;
                if (page.Controls.Find("ShortcutGroups", true).SingleOrDefault() is TabControl groups)
                {
                    foreach (TabPage group in groups.TabPages)
                    {
                        groups.SelectedTab = group;
                        CheckFields(group);
                    }
                }
                else if (page.Text == "入力プリセット")
                {
                    var mode = (ComboBox)page.Controls.Find("CaptureMode", true).Single();
                    int previous = mode.SelectedIndex;
                    mode.SelectedIndex = (int)CaptureMode.Application;
                    try
                    {
                        CheckFields(page, "InputMonitorTargetLabel");
                        mode.SelectedIndex = (int)CaptureMode.Monitor;
                        CheckFields(page, "InputApplicationWindow", "InputApplicationWindowLabel");
                        var panel = page.Controls.Find("InputMonitorTarget", true).Single();
                        foreach (Control field in panel.Controls)
                            Check(field.Width >= 120 && field.Height >= 24 && panel.ClientRectangle.Contains(field.Bounds),
                                $"{field.Name} のモニター選択欄が領域外: {field.Bounds}");
                    }
                    finally { mode.SelectedIndex = previous; }
                }
                else CheckFields(page);
            }
            }
            void CheckShortcutHeaders(DataGridView grid)
            {
                Font normal = grid.Font;
                using var larger = new Font(normal.FontFamily, normal.SizeInPoints + 4);
                foreach (Font font in new[] { normal, larger })
                {
                    grid.Font = font;
                    foreach (DataGridViewColumn column in grid.Columns)
                    {
                        int textHeight = TextRenderer.MeasureText(column.HeaderText, font).Height;
                        Check(grid.ColumnHeadersHeight >= textHeight + 8,
                            $"列見出し「{column.HeaderText}」の高さ不足: {grid.ColumnHeadersHeight} / 文字{textHeight}");
                    }
                }
                grid.Font = normal;
            }
            void CheckFields(TabPage page, params string[] omitted)
            {
                LayoutTree(form);
                if (page.Controls.Find("ResetSettingsPage", true).SingleOrDefault() is Button reset)
                {
                    var actions = reset.Parent!;
                    Check(actions.ClientRectangle.Contains(reset.Bounds), "初期化ボタンが領域外");
                    var footer = actions.Parent?.Name == "WorkShortcutFooter" ? actions.Parent : actions;
                    Check(page.Controls.Cast<Control>().Where(control => control != footer).All(control => control.Bottom <= footer.Top),
                        "ページの項目が初期化ボタンの領域と重なる: " + page.Text);
                    Check(footer.Parent == page && page.ClientRectangle.Contains(footer.Bounds), "初期化ボタンの列がスクロールの外で見えていない: " + page.Text);
                    if (footer != actions)
                    {
                        var tools = footer.Controls.Find("AdobePhotosShortcut", true).Single();
                        var revert = actions.Controls.Find("RevertPageSettings", true).Single();
                        Equal("競合ツール対策", tools.Text);
                        Check(tools.Left == 0 && tools.Top == actions.Top + revert.Top &&
                            tools.Right <= actions.Left && footer.ClientRectangle.Contains(tools.Bounds),
                            "競合ツール対策が戻すボタンと同じ行の左端に収まらない");
                    }
                }
                if (page.Text != "基本")
                {
                    var scroll = page.Controls.OfType<ScrollableControl>().SingleOrDefault(control => control.Name == "PageScroll");
                    Check(scroll is { AutoScroll: true, Dock: DockStyle.Fill }, "ページの中身がスクロール領域に入っていない: " + page.Text);
                    Check(scroll!.VerticalScroll.Visible == low,
                        $"{(low ? "低い画面でページがスクロールしない" : "設計時の大きさでスクロールバーが出る")}: {page.Text} {scroll.ClientSize} min={scroll.AutoScrollMinSize}");
                }
                if (page.Controls.Find("PresetCaptureShortcuts", true).SingleOrDefault() is DataGridView grid)
                    CheckShortcutHeaders(grid);
                foreach (var input in Descendants(page).Where(c => c is TextBox or ComboBox && c.Parent is not UpDownBase && !omitted.Contains(c.Name)))
                {
                    bool captureGrid = input.Parent!.Name is "CaptureBeforeKeysGrid" or "CaptureKeysGrid";
                    int minimumWidth = input.Name.EndsWith("EditorPreset", StringComparison.Ordinal) ? 160
                        : input.Name is "ShortcutInputPreset" or "ShortcutOutputPreset" ? 160
                        : input.Name is "ShortcutCaptureIntent" ? 110
                        : input.Name.EndsWith("Key", StringComparison.Ordinal) ? 200 : page.Text == "入力プリセット" ? 300 : 420;
                    if (captureGrid && input is ComboBox combo)
                        minimumWidth = combo.Items.Cast<object>().Max(item => TextRenderer.MeasureText(item.ToString(), combo.Font).Width)
                            + SystemInformation.VerticalScrollBarWidth + 8;
                    Check(input.Width >= minimumWidth, $"{input.Name} 幅 {input.Width}");
                    Check(input.Height >= 24, $"{input.Name} 高さ {input.Height}");
                    Check(input.Parent!.ClientRectangle.Contains(input.Bounds), $"{input.Name} が親領域外: {input.Bounds} parent={input.Parent.ClientRectangle}");
                    if (captureGrid)
                        Check(input.Bottom + input.Margin.Bottom <= input.Parent.ClientSize.Height,
                            $"{input.Name} の下余白が収まらない: {input.Bounds} margin={input.Margin} parent={input.Parent.ClientRectangle}");
                }
                foreach (var label in Descendants(page).OfType<Label>().Where(label =>
                    label.AutoSize && !omitted.Contains(label.Name) && label.Parent is TableLayoutPanel table
                    && table.GetColumn(label) == 0 && table.GetColumnSpan(label) == 1))
                {
                    Size preferred = label.GetPreferredSize(Size.Empty);
                    Check(label.Width >= preferred.Width && label.Height >= preferred.Height, $"項目名 {label.Text} が切れる: {label.Size} preferred={preferred}");
                }
            }
            foreach (string name in new[] { "CloseSettings" })
            {
                var button = form.Controls.Find(name, true).Single();
                Check(button.Width >= 90 && button.Height >= 32, $"{name} サイズ不正");
                Check(button.Parent!.ClientRectangle.Contains(button.Bounds), $"{name} が親領域外");
            }
            tabs.SelectedIndex = 0;
            var folderToggle = form.Controls.Find("OpenFolderAfterSave", true).Single();
            Check(folderToggle.Parent!.ClientRectangle.Contains(folderToggle.Bounds), "保存後のチェック項目が領域外");
            Check(folderToggle.Height >= 24 && folderToggle.Width >= 300, "保存後のチェック項目が小さい");
            var layout = form.Controls.Find("SettingsLayout", true).Single();
            layout.Dock = DockStyle.None;
            layout.Size = new Size(240, 180);
            LayoutTree(form);
            Check(categories.Parent!.ClientSize.Width < 420, "Dock断線を寸法検査で検出できない");
        });
        Run("撮影モード6種と未接続マイクIDが設定に保持される", () =>
        {
            foreach (var captureMode in Enum.GetValues<CaptureMode>().Where(mode => mode is not (CaptureMode.Application or CaptureMode.Monitor)))
            {
                using var form = NewSettings(new AppSettings { DefaultMode = captureMode, MicrophoneDeviceId = "missing" });
                var combo = (ComboBox)form.Controls.Find("CaptureMode", true).Single();
                Equal(9, combo.Items.Count);
                Equal((int)captureMode, combo.SelectedIndex);
                var microphones = (ComboBox)form.Controls.Find("MicrophoneDevice", true).Single();
                Equal("missing", ((MicrophoneInfo)microphones.SelectedItem!).Id);
            }
        });
        Run("録画操作窓の状態と停止ボタンに十分な領域がある", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings());
            form.CreateControl(); LayoutTree(form);
            var state = form.Controls.Find("RecordingState", true).Single();
            Check(state.Width >= 400 && state.Height >= 28, "録画状態表示の領域不足");
            form.SetRecording(); LayoutTree(form);
            var stop = form.Controls.Find("StopRecording", true).Single();
            Check(stop.Width >= 90 && stop.Height >= 32, "停止ボタンの領域不足");
            Check(stop.Parent!.ClientRectangle.Contains(stop.Bounds), "停止ボタンが親領域外");
            form.SetProcessing("処理中");
            Check(!stop.Enabled, "確定中に再停止可能");
        });
        Run("録画の開始・停止・一時停止・再開を状態に応じて要求する", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false);
            int starts = 0, stops = 0, cancels = 0, pauses = 0, resumes = 0;
            form.StartRequested += () => starts++;
            form.StopRequested += () => stops++;
            form.CancelRequested += () => cancels++;
            form.PauseRequested += () => pauses++;
            form.ResumeRequested += () => resumes++;
            var start = (Button)form.Controls.Find("StartRecording", true).Single();
            var stop = (Button)form.Controls.Find("StopRecording", true).Single();
            var pause = (Button)form.Controls.Find("PauseRecording", true).Single();
            var cancel = (Button)form.Controls.Find("CancelRecording", true).Single();
            Check(start.Enabled && cancel.Enabled && !stop.Enabled && !pause.Enabled, "準備中の操作が不正");
            Check(ReferenceEquals(start, form.AcceptButton) && ReferenceEquals(cancel, form.CancelButton), "準備時のEnter/Escapeが不正");
            RecordingClick(start); RecordingClick(cancel); RecordingClick(stop); RecordingClick(pause);
            Equal(1, starts); Equal(1, cancels); Equal(0, stops); Equal(0, pauses); Equal(0, resumes);
            form.SetRecording();
            Check(stop.Enabled && pause.Enabled && !start.Enabled && !cancel.Enabled, "録画中の操作が不正");
            Check(form.AcceptButton is null && form.CancelButton is null, "録画中に開始/キャンセルが既定操作として残った");
            Equal("一時停止", pause.Text);
            RecordingClick(start); RecordingClick(cancel); RecordingClick(pause); RecordingClick(stop);
            Equal(1, starts); Equal(1, cancels); Equal(1, pauses); Equal(1, stops); Equal(0, resumes);
            form.SetPaused();
            Equal("再開", pause.Text);
            Check(form.Controls.Find("RecordingState", true).Single().Text.Contains("一時停止", StringComparison.Ordinal), "一時停止の状態表示がない");
            RecordingClick(pause); RecordingClick(stop);
            Equal(1, resumes); Equal(2, stops);
            form.SetRecording();
            Equal("一時停止", pause.Text);
            Check(form.Controls.Find("RecordingState", true).Single().Text.Contains("録画中", StringComparison.Ordinal), "再開後の状態表示がない");
        });
        Run("PC音とマイクは全待機状態で個別に切替でき反映時はイベントを再発火しない", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false);
            var system = (CheckBox)form.Controls.Find("SystemAudioToggle", true).Single();
            var mic = (CheckBox)form.Controls.Find("MicrophoneToggle", true).Single();
            var systemChanges = new List<bool>(); var micChanges = new List<bool>();
            form.SystemAudioChangeRequested += systemChanges.Add;
            form.MicrophoneChangeRequested += micChanges.Add;
            Equal(Appearance.Button, system.Appearance); Equal(Appearance.Button, mic.Appearance);
            for (int mode = 0; mode < 3; mode++)
            {
                if (mode == 1) form.SetRecording(); else if (mode == 2) form.SetPaused();
                form.SetAudioState(false, true);
                Equal(mode, systemChanges.Count); Equal(mode, micChanges.Count);
                Equal("PC音: OFF", system.Text); Equal("マイク: ON", mic.Text);
                Check(system.Enabled && mic.Enabled, "音声操作が無効");
                RecordingClick(system); Equal(mode + 1, systemChanges.Count); Equal(mode, micChanges.Count);
                Check(systemChanges[^1] && system.Checked, "PC音のON要求が不正");
                RecordingClick(mic); Equal(mode + 1, micChanges.Count);
                Check(!micChanges[^1] && !mic.Checked, "マイクのOFF要求が不正");
                Equal("PC音: ON", system.Text); Equal("マイク: OFF", mic.Text);
                form.SetAudioState(false, true);
                Equal(mode + 1, systemChanges.Count); Equal(mode + 1, micChanges.Count);
            }
        });
        Run("録画処理中は全操作を拒否し準備・録画・一時停止へ戻せる", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false);
            int requests = 0;
            form.StartRequested += () => requests++; form.StopRequested += () => requests++;
            form.CancelRequested += () => requests++; form.PauseRequested += () => requests++;
            form.ResumeRequested += () => requests++; form.SystemAudioChangeRequested += _ => requests++;
            form.MicrophoneChangeRequested += _ => requests++;
            string[] names = ["StartRecording", "StopRecording", "CancelRecording", "PauseRecording", "SystemAudioToggle", "MicrophoneToggle"];
            for (int mode = 0; mode < 3; mode++)
            {
                if (mode == 1) form.SetRecording(); else if (mode == 2) form.SetPaused();
                form.SetProcessing("音声設定を反映中", false);
                Equal("音声設定を反映中", form.Controls.Find("RecordingState", true).Single().Text);
                Check(form.AcceptButton is null && form.CancelButton is null, "処理中にEnter/Escapeの既定操作が残った");
                foreach (string name in names)
                {
                    Control operation = form.Controls.Find(name, true).Single();
                    Check(!operation.Enabled, name + " が処理中も有効");
                    RecordingClick(operation);
                }
                form.SetAudioState(true, false);
                Equal(0, requests);
                form.SetControlsReady();
                Check(form.Controls.Find("SystemAudioToggle", true).Single().Enabled && form.Controls.Find("MicrophoneToggle", true).Single().Enabled, "音声操作が復帰しない");
                Equal(mode == 0, form.Controls.Find("StartRecording", true).Single().Enabled);
                Equal(mode != 0, form.Controls.Find("StopRecording", true).Single().Enabled);
                Equal(mode == 2 ? "再開" : "一時停止", form.Controls.Find("PauseRecording", true).Single().Text);
            }
        });
        Run("一時停止の時計は止まり再開・音声切替で累積時間を失わない", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false);
            var elapsed = RecordingField<System.Diagnostics.Stopwatch>(form, "elapsed");
            var timer = RecordingField<System.Windows.Forms.Timer>(form, "timer");
            Check(!elapsed.IsRunning && !timer.Enabled, "準備中に時計が進む");
            form.SetRecording();
            Check(elapsed.IsRunning && timer.Enabled, "開始後の時計が動かない");
            Check(SpinWait.SpinUntil(() => elapsed.ElapsedMilliseconds >= 20, 1000), "テスト時計が進まない");
            form.SetPaused();
            long accumulated = elapsed.ElapsedTicks;
            Check(accumulated > 0 && !elapsed.IsRunning && !timer.Enabled, "一時停止中に時計が動く");
            form.SetProcessing("マイク変更中", false); form.SetControlsReady();
            Equal(accumulated, elapsed.ElapsedTicks);
            Check(!elapsed.IsRunning && !timer.Enabled, "音声変更後に一時停止が解除された");
            form.SetRecording();
            Check(elapsed.ElapsedTicks >= accumulated && elapsed.IsRunning && timer.Enabled, "再開で累積時間をリセットした");
            form.SetProcessing("PC音変更中", false);
            Check(elapsed.IsRunning && !timer.Enabled, "映像継続中の音声変更で時計を停止した");
            long duringChange = elapsed.ElapsedTicks;
            form.SetControlsReady();
            Check(elapsed.ElapsedTicks >= duringChange && elapsed.IsRunning && timer.Enabled, "音声変更の復帰で累積時間を失った");
            form.SetProcessing("録画を確定中");
            Check(!elapsed.IsRunning && !timer.Enabled, "確定処理時間を録画時間に含める");
            accumulated = elapsed.ElapsedTicks;
            form.SetControlsReady();
            Check(elapsed.ElapsedTicks >= accumulated && elapsed.IsRunning && timer.Enabled, "処理後の時計が復帰しない");
            form.Dispose();
            Check(!elapsed.IsRunning && !timer.Enabled, "破棄後も時計が動く");
        });
        Run("録画操作窓の閉じるは準備でキャンセル・録画と一時停止で停止・処理中は拒否", () =>
        {
            using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false);
            int stopped = 0, canceled = 0;
            form.StopRequested += () => stopped++; form.CancelRequested += () => canceled++;
            Check(RecordingClose(form).Cancel, "準備中に確定せず閉じた"); Equal(1, canceled); Equal(0, stopped);
            form.SetRecording();
            Check(RecordingClose(form).Cancel, "録画中に確定せず閉じた"); Equal(1, stopped);
            form.SetPaused();
            Check(RecordingClose(form).Cancel, "一時停止中に確定せず閉じた"); Equal(2, stopped);
            form.SetProcessing("確定中");
            Check(RecordingClose(form).Cancel, "処理中に閉じた"); Equal(2, stopped); Equal(1, canceled);
        });
        Run("録画操作窓の音声トグルと一時停止は12pt・16ptでも文字と領域が収まる", () =>
        {
            foreach (float pointSize in new[] { 12F, 16F })
            {
                using var font = new Font("Yu Gothic UI", pointSize);
                using var form = new RecordingControlForm(new Rectangle(0, 0, 640, 480), new AppSettings(), false) { Font = font };
                _ = form.Handle; foreach (var child in Descendants(form)) _ = child.Handle;
                for (int mode = 0; mode < 3; mode++)
                {
                    if (mode == 1) form.SetRecording(); else if (mode == 2) form.SetPaused();
                    LayoutTree(form);
                    string[] names = mode == 0
                        ? ["RecordingState", "SystemAudioToggle", "MicrophoneToggle", "StartRecording", "CancelRecording"]
                        : ["RecordingState", "SystemAudioToggle", "MicrophoneToggle", "StopRecording", "PauseRecording"];
                    foreach (string name in names)
                    {
                        var control = form.Controls.Find(name, true).Single();
                        Check(control.Parent!.ClientRectangle.Contains(control.Bounds), $"{pointSize}pt {name} が領域外: {control.Bounds} parent={control.Parent.ClientRectangle}");
                        Size measured = TextRenderer.MeasureText(control.Text, control.Font, Size.Empty, TextFormatFlags.SingleLine);
                        Check(control.Width >= measured.Width + control.Padding.Horizontal && control.Height >= measured.Height + control.Padding.Vertical,
                            $"{pointSize}pt {name} の文字が切れる: {control.Size} text={measured} padding={control.Padding}");
                        if (control is Button)
                            Check(control.Bottom + control.Margin.Bottom <= control.Parent.ClientSize.Height,
                                $"{pointSize}pt {name} の下余白が収まらない: {control.Bounds} margin={control.Margin} parent={control.Parent.ClientRectangle}");
                    }
                    var system = form.Controls.Find("SystemAudioToggle", true).Single();
                    var mic = form.Controls.Find("MicrophoneToggle", true).Single();
                    Check(system.Width >= 200 && mic.Width >= 200 && system.Right <= mic.Left, "音声操作の幅不足または重なり");
                    Equal(system.Top, mic.Top); Equal(system.Height, mic.Height);
                    if (mode != 0)
                    {
                        var pause = form.Controls.Find("PauseRecording", true).Single();
                        var stop = form.Controls.Find("StopRecording", true).Single();
                        Check(!pause.Bounds.IntersectsWith(stop.Bounds), "停止と一時停止が重なる");
                        Equal(stop.Top, pause.Top);
                    }
                }
                var layout = form.Controls.Find("RecordingLayout", true).Single();
                Size goodSize = layout.Size;
                layout.Dock = DockStyle.None; layout.Size = new Size(240, 100); LayoutTree(form);
                Check(form.Controls.Find("SystemAudioToggle", true).Single().Width < 200, "録画UIのDock断線を検出できない");
                layout.Dock = DockStyle.Fill; LayoutTree(form); Equal(goodSize, layout.Size);
                using var normalFont = new Font("Yu Gothic UI", 12F);
                form.Font = normalFont; LayoutTree(form);
                Equal(178, form.ClientSize.Height);
            }
        });

        Run("全独自画面はBrandedFormを継承してアイコンとGDI領域を解放しEXEにアイコン資源を持つ", () =>
        {
            Type[] brandedTypes =
            [
                typeof(SettingsForm),
                typeof(HistoryForm),
                typeof(OcrNameForm),
                typeof(RegionManagerForm),
                typeof(RecordingControlForm),
                typeof(SettingsTransferForm),
                typeof(CaptureTimerForm),
                typeof(PinnedImageForm),
                typeof(RecordingSetupForm),
                typeof(ScrollCaptureForm)
            ];
            foreach (Type type in brandedTypes)
                Check(typeof(BrandedForm).IsAssignableFrom(type), $"{type.Name} が BrandedForm を継承していない");

            using (var importForm = new SettingsTransferForm(_ => new AppSettings(), _ => ""))
                Check(importForm.Icon is not null, "SettingsTransferForm(インポート) に Icon がない");
            using (var exportForm = new SettingsTransferForm(_ => { }))
                Check(exportForm.Icon is not null, "SettingsTransferForm(エクスポート) に Icon がない");
            using (var controlForm = new RecordingControlForm(new Rectangle(0, 0, 320, 240), new AppSettings(), excludeFromCapture: false))
                Check(controlForm.Icon is not null, "RecordingControlForm に Icon がない");

            Region? capturedRegion;
            using (var preview = new RegionPreviewForm(new Rectangle(0, 0, 200, 120)))
            {
                capturedRegion = preview.Region;
                Check(capturedRegion is not null, "RegionPreviewForm に Region が設定されていない");
            }
            using var probeBitmap = new Bitmap(1, 1);
            using var probeGraphics = Graphics.FromImage(probeBitmap);
            bool regionDisposed = false;
            try { nint hrgn = capturedRegion!.GetHrgn(probeGraphics); if (hrgn != 0) capturedRegion.ReleaseHrgn(hrgn); }
            catch (ArgumentException) { regionDisposed = true; }
            Check(regionDisposed, "RegionPreviewForm.Dispose で Region が解放されていない");

            string exePath = Path.ChangeExtension(typeof(AppIcon).Assembly.Location, ".exe");
            Check(File.Exists(exePath), $"検証対象の実行ファイルが見つからない: {exePath}");
            nint module = LoadIconTestModule(exePath, 0, 0x00000022 /* LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE */);
            Check(module != 0, "SSCapture.exe をデータ資源として読み込めない");
            try
            {
                bool foundGroupIcon = false;
                _ = EnumIconTestResourceNames(module, 14 /* RT_GROUP_ICON */, (_, _, _, _) => { foundGroupIcon = true; return false; }, 0);
                Check(foundGroupIcon, "SSCapture.exe に Win32 アイコン資源 (RT_GROUP_ICON) が埋め込まれていない");
            }
            finally { _ = FreeIconTestModule(module); }
        });
    }

    private delegate bool IconEnumResNameProc(nint module, nint type, nint name, nint param);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadIconTestModule(string path, nint file, uint flags);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "EnumResourceNamesW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool EnumIconTestResourceNames(nint module, nint type, IconEnumResNameProc callback, nint param);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "FreeLibrary", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool FreeIconTestModule(nint module);
    private static void RecordingClick(Control control) => control.GetType().GetMethod("OnClick",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(control, [EventArgs.Empty]);
    private static T RecordingField<T>(RecordingControlForm form, string name) => (T)typeof(RecordingControlForm)
        .GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(form)!;
    private static FormClosingEventArgs RecordingClose(RecordingControlForm form)
    {
        var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        typeof(Form).GetMethod("OnFormClosing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(form, [closing]);
        return closing;
    }
    private static SettingsForm NewSettings(AppSettings? settings = null) => new(settings ?? new AppSettings(), _ => null, _ => { }, () => [new MicrophoneInfo("test-mic", "テストマイク")]);
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (Control? parent = control.Parent; parent is not null; parent = parent.Parent) yield return parent;
    }
    private static void LayoutTree(Control root)
    {
        root.PerformLayout();
        foreach (Control child in root.Controls) LayoutTree(child);
    }
}

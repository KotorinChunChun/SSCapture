using SSCapture.Capture;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;
internal static partial class Program
{
    private static void PresetConsolidationTests()
    {
        Run("範囲選択の共通入口は保存済み精度と表示設定を渡す", () =>
        {
            var settings = new AppSettings { SnapDistancePixels = 5, GridStepPixels = 7, Grid20 = true, ShowSelectionGuide = false, LimitToStartingMonitor = false };
            foreach (Size? size in new Size?[] { null, new(80, 60) })
            {
                var options = CaptureOptions.ForInputSelection(settings, size, CaptureAnchor.BottomRight);
                Equal(size is null ? CaptureMode.Rectangle : CaptureMode.FixedRegion, options.Mode);
                Equal(CaptureIntent.Recording, options.Intent); Equal(OutputDestination.None, options.Destination);
                Equal(size, options.FixedSize); Equal(CaptureAnchor.BottomRight, options.FixedAnchor);
                Check(options.Grid20 && !options.ShowSelectionGuide && !options.LimitToStartingMonitor, "表示設定が渡らない");
                var rect = new Rectangle(0, 0, 200, 200);
                var session = new SessionController(options, new DesktopSnapshot(new Bitmap(200, 200), rect, [rect]), []);
                try { Equal(5, session.OutputSettings.SnapDistancePixels); Equal(7, session.OutputSettings.GridStepPixels); } finally { session.Cancel(); }
            }
        });
        Run("位置未指定の範囲確認は無効・座標指定で有効に戻る", () =>
        {
            using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => []);
            var check = form.Controls.Find("PreviewRegion", true).Single();
            Check(!check.Enabled, "位置未指定なのに確認できる");
            var mode = (ComboBox)form.Controls.Find("CaptureMode", true).Single();
            mode.SelectedItem = "固定位置とサイズ"; Check(check.Enabled, "固定位置モード後も確認できない");
            mode.SelectedIndex = 0; Check(!check.Enabled, "無効状態へ戻らない");
            using var tips = new ToolTip(); SettingsHelp.Apply(form, tips);
            Check((tips.GetToolTip(check) ?? "").Contains("位置が未指定"), "無効理由の説明がない");
        });
        Run("白い余白は出力の設定で変更し空欄と0の違いを説明する", () =>
        {
            var settings = new AppSettings().ApplyDefaults();
            using var form = new SettingsForm(settings, _ => null, _ => { }, () => []); using var tips = new ToolTip(); SettingsHelp.Apply(form, tips);
            var help = tips.GetToolTip(form.Controls.Find("CapturePresetEditor", true).Single()) ?? "";
            Check(help.Contains("外側の余白") && !help.Contains("入力プリセット"), "出力プリセットの説明が古い");
            string padding = tips.GetToolTip(form.Controls.Find("WhitePaddingPixels", true).Single()) ?? "";
            Check(padding.Contains("0で余白なし") && padding.Contains("空欄のときは0px") && padding.Contains("旧版で入力プリセットに余白を設定していた場合"), "空欄と0の説明がない");
        });
        Run("4画面の登録ボタンの並び・寸法と入出力の一覧幅を統一する", () =>
        {
            using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => []);
            form.Size = form.MinimumSize;
            _ = form.Handle;
            foreach (Control child in Descendants(form)) _ = child.Handle;

            (string Category, string Name)[] bars = [
                ("入力プリセット", "InputPresetActions"), ("出力プリセット", "OutputPresetActions"),
                ("外部アプリ", "ImageEditorActions"), ("外部アプリ", "VideoEditorActions"),
                ("ショートカット", "ShortcutAssignmentActions")
            ];
            foreach (var (category, name) in bars)
            {
                form.SelectCategory(category);
                LayoutTree(form);
                var row = form.Controls.Find(name, true).Single();
                var buttons = row.Controls.OfType<Button>().ToArray();
                Check(buttons.Select(b => b.Text.TrimEnd(' ', '▼')).SequenceEqual(["追加", "複製", "保存", "削除"]), "ボタンの順序が異なる");
                Size standard = buttons[0].Size;
                foreach (var button in buttons)
                {
                    Equal(standard, button.Size);
                    Check(button.Height >= TextRenderer.MeasureText(button.Text, button.Font).Height + 6, $"{button.Name}の高さ不足");
                    Check(row.ClientRectangle.Contains(button.Bounds) && button.FlatStyle == FlatStyle.Flat, $"{button.Name}の位置またはスタイルが異なる");
                }
                Check(buttons.Zip(buttons.Skip(1)).All(pair => pair.First.Right < pair.Second.Left && pair.First.Top == pair.Second.Top),
                    "登録ボタンが横一列に収まらない");
            }

            int? listWidth = null;
            foreach (var (category, listName, buttonName) in new[]
            {
                ("入力プリセット", "SavedRegions", "DefaultInputPreset"), ("出力プリセット", "CapturePresetList", "DefaultCapturePreset")
            })
            {
                form.SelectCategory(category);
                LayoutTree(form);
                var list = form.Controls.Find(listName, true).Single();
                var button = form.Controls.Find(buttonName, true).Single();
                listWidth ??= list.Width;
                Equal(listWidth.Value, list.Width);
                Equal(list.Width, button.Width);
                Check(list.Parent == button.Parent && list.Left == button.Left && button.Top - list.Bottom is >= 0 and <= 8,
                    "既定にするボタンがリスト直下に揃わない");
                string rowName = category == "入力プリセット" ? "InputPresetActions" : "OutputPresetActions";
                var actionRow = form.Controls.Find(rowName, true).Single();
                var buttons = actionRow.Controls.OfType<Button>().ToArray();
                Equal(list.Parent!.Left + list.Left, actionRow.Left + buttons[0].Left);
                Equal(list.Parent.Left + list.Right, actionRow.Left + buttons[1].Right);
                Equal((list.Width - actionRow.LogicalToDeviceUnits(8)) / 2, buttons[0].Width);
            }

            var grid = (DataGridView)form.Controls.Find("PresetCaptureShortcuts", true).Single();
            var normal = grid.Rows.Cast<DataGridViewRow>().Single(row =>
                Equals(row.Cells[0].Value, KeyDisplay.Binding("Win+Shift+S")));
            Equal<string?>("★既定を使う", normal.Cells[2].Value as string);
            Equal<string?>("★既定を使う", normal.Cells[3].Value as string);
            var group = form.Controls.Find("SelectedShortcutAssignment", true).Single();
            Check(group is GroupBox && group.Contains(form.Controls.Find("PresetCaptureShortcut", true).Single()) &&
                !group.Contains(form.Controls.Find("PresetCaptureShortcuts", true).Single()), "ショートカットの一覧と編集欄の区別がない");
        });
        Run("主キーなしで修飾キーの下書きを保持し、不正入力を拒否して保存後に無効化する", () =>
        {
            var settings = new AppSettings().ApplyDefaults() with { LastRecipeShortcut = "" };
            AppSettings? saved = null;
            using var form = new SettingsForm(settings, next => { saved = next; return null; }, _ => { }, () => []);
            form.SelectCategory("ショートカット");
            var store = (Button)form.Controls.Find("SavePresetCaptureShortcuts", true).Single();
            var key = (HotkeyEditor)form.Controls.Find("LastRecipeShortcut", true).Single();
            var combo = (ComboBox)key.Controls.Find("LastRecipeShortcutKey", true).Single();
            var control = (CheckBox)key.Controls["Ctrl"]!;
            var shift = (CheckBox)key.Controls["Shift"]!;
            Check(!store.Enabled && control.Enabled && shift.Enabled, "未変更の保存状態または修飾キーの編集可否が不正");
            control.Checked = shift.Checked = true;
            Equal("Ctrl+Shift", key.Value);
            Check(store.Enabled, "不完全な下書きが変更扱いにならない");
            var issue = (Label)form.Controls.Find("ShortcutConflict", true).Single();
            Check(issue.ForeColor == Color.DarkRed && issue.Text.Contains("修飾キーだけ"), "赤字の理由がない");
            ConsolidationClick(form, store.Name);
            Equal<AppSettings?>(null, saved);
            combo.SelectedIndex = combo.FindStringExact("F8");
            Equal("Ctrl+Shift+F8", key.Value);
            ConsolidationClick(form, store.Name);
            Equal("Ctrl+Shift+F8", saved!.LastRecipeShortcut);
            Check(!store.Enabled, "保存後も保存できる");
            combo.SelectedIndex = 0;
            ConsolidationClick(form, store.Name);
            Equal("Ctrl+Shift+F8", saved.LastRecipeShortcut);
            control.Checked = shift.Checked = false;
            ConsolidationClick(form, store.Name);
            Equal("", saved.LastRecipeShortcut);
        });
        Run("3件の出力プリセットだけをまとめて変更し、キー重複時は全件を保存しない", () =>
        {
            var settings = new AppSettings().ApplyDefaults();
            var inputs = settings.SavedRegions;
            var outputs = settings.CapturePresets;
            var rows = new PresetCaptureShortcut[]
            {
                new("Ctrl+F6", inputs[0].Id, outputs[0].Id),
                new("Alt+F7", inputs[1].Id, outputs[1].Id),
                new("Ctrl+Shift+F8", inputs[2].Id, Intent: CaptureIntent.Recording),
                new("Alt+F9", inputs[3].Id)
            };
            int commits = 0;
            AppSettings? saved = null;
            using var form = new SettingsForm(settings with { PresetCaptureShortcuts = rows }, next =>
            { saved = next; commits++; return null; }, _ => { }, () => []);
            form.SelectCategory("ショートカット");
            var list = (DataGridView)form.Controls.Find("PresetCaptureShortcuts", true).Single();
            var output = (ComboBox)form.Controls.Find("ShortcutOutputPreset", true).Single();
            var store = (Button)form.Controls.Find("SavePresetCaptureShortcuts", true).Single();
            var last = (HotkeyEditor)form.Controls.Find("LastRecipeShortcut", true).Single();
            var group = (GroupBox)form.Controls.Find("SelectedShortcutAssignment", true).Single();
            list.ClearSelection();
            foreach (int index in new[] { 0, 1, 2 }) list.Rows[index].Selected = true;
            Equal("3件を選択中", group.Text);
            Equal("混在", output.SelectedItem?.ToString());
            Check(!store.Enabled, "行選択だけで変更扱い");
            output.SelectedIndex = output.FindStringExact(outputs[2].Name);
            last.Value = rows[1].Key;
            ConsolidationClick(form, store.Name);
            Equal(0, commits);
            last.Value = settings.LastRecipeShortcut;
            list.ClearSelection();
            list.Rows[3].Selected = true;
            ConsolidationClick(form, store.Name);
            Equal(1, commits);
            var expected = rows.Select((row, index) => index == 3 ? row : row with { OutputPresetId = outputs[2].Id });
            Check(saved!.PresetCaptureShortcuts!.SequenceEqual(expected), "選択行の出力以外が変わった");
            Check(!store.Enabled, "保存後も変更扱い");
        });
        Run("新規は入力4件・出力5件と矩形コピー既定・暗転ON", () =>
        {
            var settings = new AppSettings().ApplyDefaults(); settings.Validate();
            Equal(6, settings.PresetSchemaVersion); Equal(4, settings.SavedRegions.Length); Equal(5, settings.CapturePresets.Length);
            Equal(CaptureMode.Rectangle, settings.DefaultMode); Equal(OutputDestination.Clipboard, settings.DefaultDestination);
            Check(settings.DimCaptureBackground && settings.FreezeFrame && !settings.IncludeCursor && !settings.Grid20, "標準入力の初期条件が異なる");
            Equal(0, settings.ScreenshotPaddingPixels); Equal(ScreenshotColorDepth.Original, settings.ScreenshotColorDepth);
            Equal(CaptureMetadataMode.None, settings.MetadataMode); Check(settings.PresetCaptureShortcuts!.Any(row => row.Key == "Win+Shift+S" && row.UsesNormalSelection), "通常キーの初期値がない");
            Equal("Rectangle,FixedRegion,FixedRegion,FixedRegion", string.Join(',', settings.SavedRegions.Select(p => p.Mode)));
            Check(settings.SavedRegions.All(p => !p.UseFixedCoordinates && p.FreezeFrame && p.PaddingPixels == 0 && !p.IncludeCursor && p.Shortcut == ""), "初期入力に座標・キー・加工が混入");
            Equal("960x540,800x600,320x240", string.Join(',', settings.SavedRegions.Where(p => p.Mode == CaptureMode.FixedRegion).Select(p => $"{p.Bounds.Width}x{p.Bounds.Height}")));
            foreach (var (key, content) in new[] { ("Win+Shift+T", StillClipboardContent.Text), ("Win+Shift+L", StillClipboardContent.Tsv) })
            {
                var row = settings.PresetCaptureShortcuts!.Single(row => row.Key == key);
                Check(row.UsesNormalSelection, "範囲選択で開始しない");
                Equal(content, ResolvedPresetCapture.Resolve(settings, row.InputPresetId, row.OutputPresetId).Settings.ClipboardContent);
            }
            var quick = settings.PresetCaptureShortcuts!.Single(row => row.Key == "Win+Shift+Q");
            var fixedPreset = ResolvedPresetCapture.Resolve(settings, quick.InputPresetId, quick.OutputPresetId);
            Check(!quick.UsesDirectCapture(fixedPreset.Input), "固定サイズキーが選択画面を開かない");
            Equal(new Size(800, 600), fixedPreset.Input.Bounds.Size);
            VerifyStandardFixedFrames(settings);
            Equal("囲った範囲", settings.SavedRegions.Single(p => p.IsDefault).Name); Equal("クリップボード", settings.CapturePresets.Single(p => p.IsDefault).Name);
            Check(settings.CapturePresets.Select(p => p.Destination).ToHashSet().SetEquals([OutputDestination.Clipboard, OutputDestination.File, OutputDestination.Clipboard | OutputDestination.File]), "初期出力の組合せが異なる");
            Check(settings.CapturePresets.All(p => !p.OpenFolderAfterSave && p.ColorDepth == ScreenshotColorDepth.Original && !p.Destination.HasFlag(OutputDestination.ExternalApp) && string.IsNullOrEmpty(p.VideoEditorId)), "初期出力がアプリやフォルダを開く");
        });
        Run("v3の未編集固定サイズをIDごと移行し、既定・編集済み・参照付き旧4Kを保持する", () => WithServiceDirectory(directory =>
        {
            var initial = new AppSettings().ApplyDefaults();
            SavedRegion oldFirst = LegacyFixed(PresetSettings.InitialFixedKey, 1280, 720) with { IsDefault = true };
            SavedRegion edited = LegacyFixed("initial-input-fixed-1920-1080", 1920, 1080) with { IncludeCursor = true };
            SavedRegion oldThird = LegacyFixed("initial-input-fixed-2560-1440", 2560, 1440) with { BuiltInKey = null };
            SavedRegion old4K = LegacyFixed("initial-input-fixed-3840-2160", 3840, 2160);
            SavedRegion custom = SavedRegion.FromSettings("自作の寸法", new AppSettings { DefaultMode = CaptureMode.FixedRegion,
                FixedWidth = 620, FixedHeight = 520 });
            PresetCaptureShortcut[] keys = [new("Ctrl+F6", oldFirst.Id), new("Ctrl+F7", edited.Id),
                new("Ctrl+F8", oldThird.Id), new("Ctrl+F9", old4K.Id), new("Ctrl+F10", custom.Id)];
            var legacy = initial with { PresetSchemaVersion = 3, SavedRegions = [oldFirst, edited, oldThird, old4K, custom],
                PresetCaptureShortcuts = keys, FixedWidth = 1280, FixedHeight = 720 };

            string path = Path.Combine(directory, "settings.json");
            string raw = System.Text.Json.JsonSerializer.Serialize(legacy, SettingsStore.Options);
            File.WriteAllText(path, raw);
            var store = new SettingsStore(path);
            var migrated = store.Load(out string? warning);
            Equal<string?>(null, warning);
            Equal(raw, File.ReadAllText(path));
            Equal(oldFirst.Id, migrated.SavedRegions.Single(region => region.IsDefault).Id);
            Equal(new Size(960, 540), new Size(migrated.FixedWidth, migrated.FixedHeight));
            Equal(edited with { BuiltInKey = null, Layout = migrated.SavedRegions.Single(p => p.Id == edited.Id).Layout },
                migrated.SavedRegions.Single(p => p.Id == edited.Id));
            Equal(new Size(320, 240), migrated.SavedRegions.Single(p => p.Id == oldThird.Id).Bounds.Size);
            Equal(old4K.Bounds, migrated.SavedRegions.Single(p => p.Id == old4K.Id).Bounds);
            Check(migrated.PresetCaptureShortcuts!.Take(keys.Length).SequenceEqual(keys), "ショートカットの参照を書き換えた");
            Equal(custom.Bounds, ResolvedPresetCapture.Resolve(migrated, custom.Id, null).Input.Bounds);
            VerifyStandardFixedFrames(migrated);
            store.Save(migrated);
            Equal(raw, File.ReadAllText(path + ".presets-v3.bak"));
            var roundtrip = store.Load(out warning);
            Equal<string?>(null, warning);
            SettingsEqual(migrated, roundtrip);

            var withCustomDefault = (legacy with
            {
                SavedRegions = [oldFirst with { IsDefault = false }, edited, oldThird, old4K, custom with { IsDefault = true }],
                PresetCaptureShortcuts = keys.Where(key => key.InputPresetId != old4K.Id).ToArray()
            }).ApplyDefaults();
            Equal(custom.Id, withCustomDefault.SavedRegions.Single(p => p.IsDefault).Id);
            Equal(old4K.Bounds, ResolvedPresetCapture.Resolve(withCustomDefault, old4K.Id, null).Input.Bounds);
            Equal(custom.Bounds.Size, new Size(withCustomDefault.FixedWidth, withCustomDefault.FixedHeight));
        }));
        Run("入力プリセットの初期化は新しい寸法を復元し、新規の固定サイズも960×540で保存する", () =>
        {
            var defaults = new AppSettings().ApplyDefaults();
            var changed = defaults with { SavedRegions = defaults.SavedRegions
                .Where(p => p.Bounds.Width != 800)
                .Select(p => p.BuiltInKey == PresetSettings.InitialFixedKey ? p with { Bounds = new(0, 0, 700, 400) } : p).ToArray() };
            var restored = StandardRegistrationReset.RestoreInputs(changed).ApplyDefaults();
            restored.Validate();
            VerifyStandardFixedFrames(restored);
            using var form = new SettingsForm(restored, _ => null, _ => { }, () => []);
            var add = form.Controls.Find("AddInputPreset", true).Single();
            ((ToolStripMenuItem)add.ContextMenuStrip!.Items["NewInputPreset"]!).PerformClick();
            var mode = (ComboBox)form.Controls.Find("CaptureMode", true).Single();
            mode.SelectedIndex = (int)CaptureMode.FixedRegion;
            Equal(960m, ((NumericUpDown)form.Controls.Find("FixedWidth", true).Single()).Value);
            Equal(540m, ((NumericUpDown)form.Controls.Find("FixedHeight", true).Single()).Value);
        });
        Run("旧版のT割り当てを保持しLだけを追加し、Adobe検出時に対象キーだけ警告する", () =>
        {
            var defaults = new AppSettings().ApplyDefaults();
            var old = defaults with { PresetSchemaVersion = 4,
                CapturePresets = defaults.CapturePresets.Where(p => p.ClipboardContent == StillClipboardContent.Image).ToArray(),
                PresetCaptureShortcuts = [new("Win+Shift+T")] };
            var migrated = old.EnsurePresets();
            migrated.Validate();
            Equal<string?>(null, migrated.PresetCaptureShortcuts!.Single(p => p.Key == "Win+Shift+T").OutputPresetId);
            Equal("initial-output-tsv", migrated.PresetCaptureShortcuts!.Single(p => p.Key == "Win+Shift+L").OutputPresetId);
            using var editor = new PresetCaptureShortcutEditor(migrated.PresetCaptureShortcuts!, () => { });
            var warning = (Label)editor.Controls.Find("ShortcutConflict", true).Single();
            Equal(Color.DarkRed, warning.ForeColor);
            Equal("", warning.Text);
            var key = (HotkeyEditor)editor.Controls.Find("PresetCaptureShortcut", true).Single();
            editor.LoadRows([new("Win+Shift+S")]);
            Equal("", warning.Text);
            editor.SetAdobePhotosDetected(true);
            Equal("競合しています", warning.Text);
            editor.LoadRows([new("Win+Shift+L")]);
            Equal("", warning.Text); Equal("Win+Shift+L", key.Value);
        });
        Run("OCR標準名を移行し、独自名・同名の自作項目・ショートカットを保持", () =>
        {
            var defaults = new AppSettings().ApplyDefaults();
            var text = defaults.CapturePresets.Single(p => p.Name == "OCR（文字列）");
            var table = defaults.CapturePresets.Single(p => p.Name == "OCR（表）");
            var custom = text with { Id = "custom-text", BuiltInKey = null };
            var old = defaults with { PresetSchemaVersion = 5, CapturePresets = [
                text with { Name = "テキスト（OCR）" }, table with { Name = "表（TSV）" }, custom] };
            var migrated = old.EnsurePresets();
            Equal(text with { Name = "OCR（文字列） 2" }, migrated.CapturePresets[0]);
            Equal(table, migrated.CapturePresets[1]); Equal(custom, migrated.CapturePresets[2]);
            Equal(old.PresetCaptureShortcuts, migrated.PresetCaptureShortcuts);
            var renamed = old with { CapturePresets = [text with { Name = "自分の文字認識" }] };
            Equal(renamed.CapturePresets.Single(), renamed.EnsurePresets().CapturePresets.Single());
        });
        Run("初期候補追加はv1の既定・ID・値と重複名を保持", () =>
        {
            var baseline = new AppSettings { DefaultMode = CaptureMode.Freeform, ScreenshotPaddingPixels = 17, IncludeCursor = true, DimCaptureBackground = false };
            var input = SavedRegion.FromSettings("ウィンドウ", baseline) with { Id = "initial-input-window", IsDefault = true };
            var output = CapturePreset.FromSettings("ファイル保存", baseline) with { Id = "initial-output-file", IsDefault = true };
            var legacy = baseline with { PresetSchemaVersion = 1, SavedRegions = [input], CapturePresets = [output] };
            var next = legacy.ApplyDefaults(); next.Validate();
            Equal(5, next.SavedRegions.Length); Equal(5, next.CapturePresets.Length);
            Equal(input, next.SavedRegions.Single(p => p.IsDefault)); Equal(output, next.CapturePresets.Single(p => p.IsDefault));
            Equal(17, next.ScreenshotPaddingPixels); Equal(CaptureMode.Freeform, next.DefaultMode); Check(next.IncludeCursor && !next.DimCaptureBackground, "既存条件が上書きされた");
            Equal(5, next.SavedRegions.Select(p => p.Id).Distinct().Count()); Equal(5, next.SavedRegions.Select(p => p.Name).Distinct().Count());
            Equal(5, next.CapturePresets.Select(p => p.Id).Distinct().Count()); Equal(5, next.CapturePresets.Select(p => p.Name).Distinct().Count());
        });
        Run("初期候補は3件以上の既存登録へ追加せず削除後も復活しない", () =>
        {
            var settings = new AppSettings().EnsurePresets();
            var many = settings with { PresetSchemaVersion = 1,
                SavedRegions = [..settings.SavedRegions, settings.SavedRegions[0] with { Id = "custom-input", Name = "追加", IsDefault = false }],
                CapturePresets = [..settings.CapturePresets, settings.CapturePresets[0] with { Id = "custom-output", Name = "追加", IsDefault = false }] };
            var next = many.EnsurePresets(); Equal(5, next.SavedRegions.Length); Equal(6, next.CapturePresets.Length);
            var removed = settings with { SavedRegions = [settings.SavedRegions.Single(p => p.IsDefault)], CapturePresets = [settings.CapturePresets.Single(p => p.IsDefault)],
                PresetCaptureShortcuts = settings.PresetCaptureShortcuts!.Where(row => row.InputPresetId is null && row.OutputPresetId is null).ToArray() };
            Check(ReferenceEquals(removed, removed.EnsurePresets()), "削除済み候補を再追加した"); removed.Validate();
        });
        Run("コピー用の無効保存先は新規ファイル候補へ流用しない", () =>
        {
            var settings = new AppSettings { SaveDirectory = "relative", FileNamePattern = "{unknown}" }.ApplyDefaults();
            settings.Validate(); Equal("relative", settings.SaveDirectory); Equal("{unknown}", settings.FileNamePattern);
            foreach (var preset in settings.CapturePresets.Where(p => p.Destination.HasFlag(OutputDestination.File)))
            { preset.Validate(); Check(Path.IsPathFullyQualified(preset.SaveDirectory), "無効な保存先を流用"); Equal(FileNamePattern.Default, preset.FileNamePattern); }
        });
        Run("v1候補追加は読込だけでは保存せず初回保存時に原本退避", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var current = new AppSettings().EnsurePresets(); var legacy = current with { PresetSchemaVersion = 1, SavedRegions = [current.SavedRegions[0]], CapturePresets = [current.CapturePresets[0]], DimCaptureBackground = false,
                PresetCaptureShortcuts = current.PresetCaptureShortcuts!.Where(row => row.InputPresetId is null && row.OutputPresetId is null).ToArray() };
            string json = System.Text.Json.JsonSerializer.Serialize(legacy); File.WriteAllText(path, json);
            var store = new SettingsStore(path); var loaded = store.Load(out var warning); Equal<string?>(null, warning); Equal(4, loaded.SavedRegions.Length); Equal(json, File.ReadAllText(path));
            store.Save(loaded); Equal(json, File.ReadAllText(path + ".presets-v1.bak"));
            var restored = store.Load(out warning); Equal<string?>(null, warning); SettingsEqual(loaded, restored); Check(!restored.DimCaptureBackground, "明示OFFを変更");
            store.Save(restored); Equal(json, File.ReadAllText(path + ".presets-v1.bak"));
        }));
        Run("初期候補は設定一覧と撮影中メニューの双方から選択可能", () =>
        {
            var settings = new AppSettings().ApplyDefaults();
            using var form = new SettingsForm(settings, _ => null, _ => { }, () => []);
            Equal(4, ((ListBox)form.Controls.Find("SavedRegions", true).Single()).Items.Count);
            Equal(5, ((ListBox)form.Controls.Find("CapturePresetList", true).Single()).Items.Count);
            Check(((CheckBox)form.Controls.Find("DimCaptureBackground", true).Single()).Checked, "新規設定UIが暗転OFF");
            using var menu = new CaptureContextMenu(settings.DefaultDestination, _ => { }, () => { }, () => { },
                inputPresets: settings.SavedRegions, applyInputPreset: _ => { }, presets: settings.CapturePresets, applyPreset: _ => { });
            Equal(4, menu.Command("InputPresetMenu").DropDownItems.Count); Equal(5, menu.Command("CapturePresetMenu").DropDownItems.Count);
        });
        Run("統合画面は9分類と内部区分で旧入力・命名ページを重複表示しない", () =>
        {
            using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => []);
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            Equal("基本,通知,入力プリセット,出力プリセット,ショートカット,外部アプリ,コマンド生成,履歴,バージョン情報", string.Join(',', tabs.TabPages.Cast<TabPage>().Select(p => p.Text)));
            var input = tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "入力プリセット"); var output = tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "出力プリセット");
            Check(output.Contains(form.Controls.Find("WhitePaddingPixels", true).Single()), "出力に白い余白がない");
            Check(output.Contains(form.Controls.Find("ScreenshotColorDepth", true).Single()), "出力に減色がない");
            Check(tabs.TabPages[0].Contains(form.Controls.Find("LimitToStartingMonitor", true).Single()), "モニター制限が基本にない");
            Check(!((RegionManagerForm)input.Controls[0]).AutoScroll, "入力にスクロールがある");
            Check(input.Contains(form.Controls.Find("SystemAudio", true).Single()), "録画音声が入力にない");
            Equal("取得条件,座標・寸法,録画・音声", string.Join(',', ((TabControl)form.Controls.Find("InputPresetSections", true).Single()).TabPages.Cast<TabPage>().Select(p => p.Text)));
        });
        Run("入力の複製・既定・削除保護と保存", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings(), s => { saved = s; return null; }, _ => { }, () => []);
            var editor = (RegionManagerForm)form.Controls.Find("RegionManagerForm", true).Single();
            ConsolidationClick(form, "DuplicateInputPreset"); form.Controls.Find("RegionName", true).Single().Text = "ウィンドウ用";
            ((ComboBox)form.Controls.Find("CaptureMode", true).Single()).SelectedIndex = (int)CaptureMode.Window;
            ConsolidationClick(form, "DefaultInputPreset"); Equal(5, editor.Regions.Length); Equal(1, editor.Regions.Count(p => p.IsDefault));
            ConsolidationClick(form, "DeleteRegion"); Equal(5, editor.Regions.Length);
            Check(saved is not null, "保存しない"); Equal(CaptureMode.Window, saved!.DefaultMode);
            Equal("ウィンドウ用", saved.SavedRegions.Single(p => p.IsDefault).Name);
            Equal("ウィンドウ用", form.Controls.Find("RegionName", true).Single().Text);
        });
        Run("出力の複製・既定は減色と命名を切り替え入力余白を維持", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings { ScreenshotPaddingPixels = 12 }, s => { saved = s; return null; }, _ => { }, () => []);
            var editor = (CapturePresetEditor)form.Controls.Find("CapturePresetEditor", true).Single();
            ConsolidationClick(form, "DuplicateCapturePreset"); form.Controls.Find("CapturePresetName", true).Single().Text = "16色";
            ((ComboBox)form.Controls.Find("ScreenshotColorDepth", true).Single()).SelectedIndex = (int)ScreenshotColorDepth.Indexed4;
            form.Controls.Find("FileNamePattern", true).Single().Text = "sample.{ext}";
            ConsolidationClick(form, "DefaultCapturePreset"); ConsolidationClick(form, "DeleteCapturePreset"); Equal(6, editor.Presets.Length);
            Check(saved is not null, "出力の既定が保存されない");
            Equal(ScreenshotColorDepth.Indexed4, saved!.ScreenshotColorDepth); Equal("sample.{ext}", saved.FileNamePattern); Equal(12, saved.ScreenshotPaddingPixels);
            Equal("16色", saved.CapturePresets.Single(p => p.IsDefault).Name);
        });
        Run("外部アプリの複製と保存は一覧だけを確定し基本設定の下書きを保つ", () =>
        {
            var initial = new AppSettings().ApplyDefaults();
            AppSettings saved = initial;
            using var form = new SettingsForm(initial, next => { saved = next; return null; }, _ => { }, () => []);
            form.SelectCategory("外部アプリ");
            ((CheckBox)form.Controls.Find("DimCaptureBackground", true).Single()).Checked = !initial.DimCaptureBackground;
            string originalId = initial.ImageEditors.Single().Id;
            ConsolidationClick(form, "ImageEditorDuplicate");
            Equal(initial.ImageEditors.Single().Name + "のコピー", form.Controls.Find("ImageEditorName", true).Single().Text);
            ConsolidationClick(form, "ImageEditorStore");
            Equal(2, saved.ImageEditors.Length);
            Equal(initial.ImageEditors.Single(), saved.ImageEditors.Single(app => app.Id == originalId));
            Equal(originalId, saved.SelectedImageEditorId);
            Equal(initial.DimCaptureBackground, saved.DimCaptureBackground);
            string newId = saved.ImageEditors.Single(app => app.Id != originalId).Id;
            ConsolidationClick(form, "ImageEditorDelete");
            Check(saved.ImageEditors.All(app => app.Id != newId), "複製したアプリの削除が保存されない");
        });
        Run("スナップ数値と共通表示設定を保存してプリセットと独立維持", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings(), s => { saved = s; return null; }, _ => { }, () => []);
            ((NumericUpDown)form.Controls.Find("SnapDistancePixels", true).Single()).Value = 5;
            ((NumericUpDown)form.Controls.Find("GridStepPixels", true).Single()).Value = 7;
            ((CheckBox)form.Controls.Find("GridEnabled", true).Single()).Checked = true;
            ApplySettingsPage(form, "基本"); Equal(5, saved!.SnapDistancePixels); Equal(7, saved.GridStepPixels); Check(saved.Grid20, "刻み設定が反映されない");
            saved.Validate();
        });
        Run("入力と出力の一時差分とリセットは相互に影響しない", () =>
        {
            var session = MenuSession();
            try
            {
                Check(!session.InputPresetModified && !session.OutputPresetModified, "開始直後に変更扱い");
                session.ChangePadding(10); session.ChangeColor(ScreenshotColorDepth.Indexed4); session.ChangeAspectRatio(CaptureAspectRatio.Wide);
                Check(session.InputPresetModified && session.OutputPresetModified, "差分が表示されない");
                Check(session.SelectionMenu.Command("InputPresetMenu").Text!.Contains("変更あり"), "入力の変更表示がない");
                session.ResetOutputPreset(); Equal(0, session.OutputSettings.ScreenshotPaddingPixels); Check(!session.OutputPresetModified && session.InputPresetModified, "出力復元が入力へ影響");
                session.ChangeColor(ScreenshotColorDepth.Indexed8); WaitHistory(session.ResetInputPresetAsync());
                Check(!session.InputPresetModified && session.OutputPresetModified, "入力復元が出力へ影響");
                Equal(ScreenshotColorDepth.Indexed8, session.OutputSettings.ScreenshotColorDepth);
            }
            finally { session.Cancel(); }
        });
        Run("撮影中の保存詳細は検証後だけ適用しプリセットを不変に保つ", () =>
        {
            var session = MenuSession();
            try
            {
                string original = session.OutputSettings.FileNamePattern;
                session.ChangeOutputDetails(session.OutputSettings.SaveDirectory, "test_{##}.{ext}", "-");
                Check(session.OutputPresetModified, "詳細編集を差分としない");
                try { session.ChangeOutputDetails("relative", "{unknown}", "-"); throw new Exception("無効な詳細を適用"); } catch (ArgumentException) { }
                Equal("test_{##}.{ext}", session.OutputSettings.FileNamePattern);
                session.ResetOutputPreset(); Equal(original, session.OutputSettings.FileNamePattern);
            }
            finally { session.Cancel(); }
        });
        Run("入力プリセットの画面再取得失敗は元のプリセット選択も保持", () =>
        {
            var session = MenuSession((_, _) => throw new IOException("失敗"));
            try
            {
                var preset = SavedRegion.FromSettings("別入力", session.OutputSettings with { IncludeCursor = true, FixedWidth = 100, FixedHeight = 80, DefaultMode = CaptureMode.FixedRegion });
                WaitHistory(session.ApplyInputPresetAsync(preset));
                Check(!session.OutputSettings.IncludeCursor && !session.InputPresetModified, "失敗した入力を採用");
                Check(!session.SelectionMenu.Command("InputPresetMenu").Text!.Contains("別入力"), "失敗したプリセット名を表示");
            }
            finally { session.Cancel(); }
        });
        Run("プリセット移行は初回保存時に旧原本を退避し再移行しない", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json"), old = "{\"SchemaVersion\":3,\"ScreenshotPaddingPixels\":12}";
            File.WriteAllText(path, old); var store = new SettingsStore(path); var settings = store.Load(out var warning);
            Equal<string?>(null, warning); Equal(old, File.ReadAllText(path)); store.Save(settings);
            Equal(old, File.ReadAllText(path + ".presets-v0.bak")); var loaded = store.Load(out warning); SettingsEqual(settings, loaded);
            store.Save(loaded); Equal(old, File.ReadAllText(path + ".presets-v0.bak"));
        }));
        Run("旧設定から既定を生成し入出力と固有余白を欠落なく移行", () =>
        {
            var old = new AppSettings { IncludeCursor = true, ScreenshotPaddingPixels = 12, RecordMicrophone = true,
                ScreenshotColorDepth = ScreenshotColorDepth.Indexed4, CapturePresets = [new() { Name = "資料", PaddingPixels = 50 }] };
            var migrated = old.EnsurePresets(); migrated.Validate();
            Equal(1, migrated.SavedRegions.Count(p => p.IsDefault)); Equal(1, migrated.CapturePresets.Count(p => p.IsDefault));
            Check(migrated.SavedRegions.Any(p => p.PaddingPixels == 50), "旧出力の余白を失った");
            var projected = migrated.ApplyDefaults(); Equal(12, projected.ScreenshotPaddingPixels);
            Check(projected.IncludeCursor && projected.RecordMicrophone, "移行で取得条件や録画音声を失った");
            Check(ReferenceEquals(migrated, migrated.EnsurePresets()), "重複移行した");
            var output = CapturePreset.FromSettings("出力", old with { ScreenshotColorDepth = ScreenshotColorDepth.Indexed8 });
            var result = output.Apply(projected); Equal(12, result.ScreenshotPaddingPixels); Equal(ScreenshotColorDepth.Indexed8, result.ScreenshotColorDepth);
            var input = SavedRegion.FromSettings("入力", old with { ScreenshotPaddingPixels = 20, DefaultMode = CaptureMode.Window });
            result = input.Apply(result); Equal(20, result.ScreenshotPaddingPixels); Equal(CaptureMode.Window, result.DefaultMode);
            Equal(ScreenshotColorDepth.Indexed8, result.ScreenshotColorDepth); Check(result.RecordMicrophone, "入力プリセットが録画音声を変えた");
        });
        Run("座標なしプリセットは画面構成なしで有効・既定は各1件", () =>
        {
            var settings = new AppSettings().EnsurePresets(); settings.Validate();
            settings.SavedRegions[0].Validate();
            try { (settings with { SavedRegions = [] }).Validate(); throw new Exception("既定なしを受理した"); } catch (ArgumentException) { }
            var duplicate = settings.SavedRegions[0] with { Id = "second" };
            try { (settings with { SavedRegions = [settings.SavedRegions[0], duplicate] }).Validate(); throw new Exception("複数既定を受理した"); } catch (ArgumentException) { }
        });
        Run("スナップ距離とグリッド間隔はそれぞれ20pxが既定の独立設定", () =>
        {
            Equal(20, new AppSettings().SnapDistancePixels); Equal(20, new AppSettings().GridStepPixels);
            var snap = new SelectionSnap([], [new(100, 100, 100, 100)], 5);
            Equal(new Point(100, 130), snap.Apply(new(105, 130))); Equal(new Point(106, 130), snap.Apply(new(106, 130)));
            var gesture = new SelectionGesture(CaptureMode.Rectangle, [new(-200, -200, 600, 600)], []) { Grid20 = true };
            gesture.SetSnapPrecision(5, 7); gesture.Begin(new(-100, -100), new(1, 1)); gesture.Move(new(-83, -83));
            Equal(new Size(14, 14), gesture.Selection.Size);
            gesture.Move(new(-110, -110)); Equal(new Size(7, 7), gesture.Selection.Size);
            gesture.ExpandMonitors([new(-200, -200, 700, 700)]); Equal(5, gesture.SnapDistancePixels); Equal(7, gesture.GridStepPixels);
        });
        Run("extは静止画・録画・OCR省略・連番で重複拡張子を付けない", () =>
        {
            var at = new DateTimeOffset(2026, 10, 22, 12, 34, 56, TimeSpan.Zero);
            Equal("20261022_123456.png", FileNamePattern.Expand(FileNamePattern.Default, at, CaptureIntent.Screenshot));
            Equal("20261022_123456.mp4", FileNamePattern.Expand(FileNamePattern.Default, at, CaptureIntent.Recording));
            Equal("sample.png", FileNamePattern.Expand("sample_{ocr}.{ext}", at, CaptureIntent.Screenshot));
            Equal("sample_02.mp4", FileNamePattern.Expand("sample_{##}.{ext}", at, CaptureIntent.Recording, sequence: 2));
            Equal("legacy.mp4", FileNamePattern.Expand("legacy.png", at, CaptureIntent.Recording));
        });
        Run("スナップ精度の不正値を拒否し次の撮影へ一時値を漏らさない", () =>
        {
            foreach (int value in new[] { 0, -1, 32769 })
            {
                try { new AppSettings { GridStepPixels = value }.Validate(); throw new Exception("刻み幅を受理した"); } catch (ArgumentException) { }
                try { new SelectionSnap([], [], value); throw new Exception("吸着距離を受理した"); } catch (ArgumentException) { }
            }
            var settings = new AppSettings(); var session = MenuSession(settings: settings);
            try { session.ChangeSnapPrecision(3, 9); Equal(3, session.OutputSettings.SnapDistancePixels); Equal(20, settings.SnapDistancePixels); }
            finally { session.Cancel(); }
        });
    }
    private static void ConsolidationClick(Control form, string name)
    {
        if (form.Controls.Find(name, true).FirstOrDefault() is Control button)
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(button, [EventArgs.Empty]);
        else
            Descendants(form).Where(c => c.ContextMenuStrip is not null).SelectMany(c => c.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>()).Single(i => i.Name == name).PerformClick();
    }
    private static Button SettingsApplyButton(SettingsForm form, string category, string? section = null)
    {
        var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
        var page = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == category);
        if (section is not null)
        {
            var groups = (TabControl)page.Controls.Find("ShortcutGroups", true).Single();
            page = groups.TabPages.Cast<TabPage>().Single(tab => tab.Text == section);
        }
        return (Button)page.Controls.Find("ApplyPageSettings", true).Single();
    }

    private static void ApplySettingsPage(SettingsForm form, string page, string? section = null)
    {
        var button = SettingsApplyButton(form, page, section);
        if (button.Enabled) RecordingClick(button);
    }
    private static SavedRegion LegacyFixed(string id, int width, int height) =>
        SavedRegion.FromSettings($"固定サイズ {width}×{height}", new AppSettings { DefaultMode = CaptureMode.FixedRegion,
            FixedWidth = width, FixedHeight = height }) with { Id = id, BuiltInKey = id };

    private static void VerifyStandardFixedFrames(AppSettings settings)
    {
        Size[] expected = [new(960, 540), new(800, 600), new(320, 240)];
        var presets = settings.SavedRegions.Where(p => p.Mode == CaptureMode.FixedRegion && p.BuiltInKey is not null).ToArray();
        Check(presets.Select(p => p.Bounds.Size).SequenceEqual(expected), "標準固定サイズが異なる");
        Rectangle screen = new(-1920, -100, 1920, 1080);
        Point origin = new(-1600, 40);
        foreach (var size in expected)
        {
            var preset = presets.Single(p => p.Bounds.Size == size);
            var session = new SessionController(new(CaptureMode.Rectangle, CaptureIntent.Screenshot, OutputDestination.None,
                ShowSelectionGuide: false, OutputSettings: settings), new DesktopSnapshot(new Bitmap(screen.Width, screen.Height), screen, [screen]),
                [], initialPointer: origin);
            try
            {
                session.ApplyInputPresetAsync(preset).GetAwaiter().GetResult();
                Equal(new Rectangle(origin, size), session.Selection);
                Check(session.HandleCommandKey(Keys.Enter) && session.Completion.IsCompletedSuccessfully, "固定枠を確定できない");
                using var outcome = session.Completion.Result;
                Equal(new Rectangle(origin, size), outcome.Selection!.Bounds);
                Equal(size, outcome.Image!.Size);
            }
            finally { session.Cancel(); }
        }
    }
}

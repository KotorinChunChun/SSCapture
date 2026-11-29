using System.Reflection;
using SSCapture.Capture;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void ApplicationPresetTests()
    {
        var app = new CaptureApplication("資料アプリ", "fixture.exe");
        var preset = SavedRegion.FromSettings("資料用", new AppSettings()) with
        {
            Id = "fixture-application", Mode = CaptureMode.Application, Application = app
        };
        var first = new CaptureWindow(new(40, 60, 30, 20), "資料 A", 0x1234, 100, 101);
        var reopened = new CaptureWindow(new(-20, 35, 45, 30), "再起動後", 0x5678, 201, 202);
        var other = first with { Handle = 0x0011, ProcessId = 103, Title = first.Title };
        ApplicationCaptureWindow[] windows = [new(app, first), new(app with { Executable = "FIXTURE.EXE" }, reopened),
            new(new("別のアプリ", "unrelated.exe"), other)];

        Run("対象アプリを取得条件の直下で選んで保存し、終了後もアプリ名を表示", () =>
        {
            var settings = CaptureCommandSettings();
            SavedRegion original = settings.SavedRegions.Single(p => p.IsDefault);
            var displays = new DisplayLayout("fixture-monitor", "DISPLAY1", new(0, 0, 1600, 900), 96, 96);
            SavedRegion? captured = null;
            bool appRunning = true;
            using var form = new RegionManagerForm(settings.SavedRegions, null, _ => Task.FromResult<Rectangle?>(null),
                regions => { captured = regions.Single(p => p.Id == original.Id); return null; },
                () => [displays], profileSettings: settings, applicationWindows: () => appRunning ? windows : []);
            form.EnableAutoSave();
            var mode = (ComboBox)form.Controls.Find("CaptureMode", true).Single();
            var target = (ComboBox)form.Controls.Find("InputApplicationWindow", true).Single();
            var conditions = (TableLayoutPanel)mode.Parent!;
            Equal(CaptureApplication.ModeLabel, (string)mode.Items[(int)CaptureMode.Application]!);
            Equal(conditions.GetRow(mode) + 1, conditions.GetRow(target));
            mode.SelectedIndex = (int)CaptureMode.Application;
            Check(captured is null, "対象が未選択の変更を自動保存した");
            void DropDown() => typeof(ComboBox).GetMethod("OnDropDown", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(target, [EventArgs.Empty]);
            DropDown();
            Equal(4, target.Items.Count);
            Equal("資料アプリ — 資料 A", target.Items[1]!.ToString());
            target.SelectedIndex = 1;
            Equal(app, captured?.Application);
            Equal(original.Id, captured?.Id);
            Equal(CaptureMode.Application, captured?.Mode);
            Equal(app.Name, target.SelectedItem?.ToString());
            appRunning = false;
            DropDown();
            Equal(1, target.Items.Count);
            Equal(app.Name, target.SelectedItem?.ToString());
        });

        Run("入力プリセット一覧だけで標準固定サイズの重複を省く", () =>
        {
            var fixedPresets = CaptureCommandSettings().SavedRegions.Where(p => p.BuiltInKey?.StartsWith("initial-input-fixed", StringComparison.Ordinal) == true).ToArray();
            Equal(3, fixedPresets.Length);
            foreach (var fixedPreset in fixedPresets)
                Equal(fixedPreset.Name, RegionManagerForm.FormatPresetListItem(fixedPreset with { IsDefault = false }, false));
            var selected = fixedPresets.Single(p => p.Bounds.Size == new Size(800, 600)) with
            {
                IsDefault = true, Shortcut = "Win+Ctrl+Q"
            };
            Equal("★ 固定サイズ 800×600 / " + KeyDisplay.Binding(selected.Shortcut),
                RegionManagerForm.FormatPresetListItem(selected, true));
            Equal("★ 資料用 / 固定サイズ", RegionManagerForm.FormatPresetListItem(selected with { Name = "資料用" }, false));
            Equal("資料用 / 資料アプリ", RegionManagerForm.FormatPresetListItem(preset, false));
        });

        Run("アプリ指定と既存のプリセットID・キーを隔離設定で保存し直せる", () => WithOutputDirectory(directory =>
        {
            var original = CaptureCommandSettings();
            var binding = new PresetCaptureShortcut("Win+Ctrl+F9", preset.Id);
            var settings = (original with
            {
                SavedRegions = [.. original.SavedRegions.Select(region => region with { IsDefault = false }), preset with { IsDefault = true }],
                PresetCaptureShortcuts = [.. original.PresetCaptureShortcuts!, binding]
            }).ApplyDefaults();
            var store = new SettingsStore(Path.Combine(directory, "settings.json"));
            store.Save(settings);
            var loaded = store.Load(out string? warning);
            Equal<string?>(null, warning);
            Equal(CaptureMode.Application, loaded.DefaultMode);
            var resolved = ResolvedPresetCapture.Resolve(loaded, binding.InputPresetId, null);
            Equal(app, resolved.Input.Application);
            Check(!binding.UsesDirectCapture(resolved.Input), "アプリ指定を旧固定座標の直接撮影に渡した");
            Equal(binding, loaded.PresetCaptureShortcuts!.Single(row => row.InputPresetId == preset.Id));
            foreach (var old in original.SavedRegions)
                Equal(old.Name, loaded.SavedRegions.Single(region => region.Id == old.Id).Name);
            CaptureCommandReject(() => (preset with { Application = null }).Validate());
            CaptureCommandReject(() => (preset with { Application = app with { Executable = @"C:\test\fixture.exe" } }).Validate());
        }));

        Run("アプリ指定CLIは複数候補の選択後に一度待ち、選んだ窓全体を出力", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var original = CaptureCommandSettings();
            var outputPreset = original.CapturePresets.Single(p => p.IsDefault) with
            {
                Destination = OutputDestination.File, SaveDirectory = directory, FileNamePattern = "{apptitle}_{exename}.{ext}",
                OpenFolderAfterSave = false, MetadataMode = CaptureMetadataMode.None
            };
            var delayed = preset with { StartDelay = CaptureStartDelay.ThreeSeconds, IncludeCursor = true };
            var settings = original with { SavedRegions = [.. original.SavedRegions, delayed],
                CapturePresets = original.CapturePresets.Select(p => p.IsDefault ? outputPreset : p).ToArray() };
            var request = CaptureCommandLine.Parse(["--capture-preset", "--input-preset", preset.Id]);
            var command = CaptureCommandLine.Resolve(request, settings);
            using var output = new OutputRouter(Path.Combine(directory, "work"), readDisplays: () => []);
            List<string> calls = [];
            string? error = null;
            int exit = await CaptureCommandRunner.ExecuteAsync(command, output, report: (message, failed) => { if (failed) error = message; },
                select: options => CaptureSession.SelectApplicationAsync(options,
                    readWindows: () => { calls.Add("read"); return windows; },
                    chooseWindow: matches =>
                    {
                        calls.Add("pick");
                        Check(matches.Select(item => item.Window).SequenceEqual([first, reopened]), "実行ファイル名が違う窓が入った");
                        return matches[1].Window;
                    },
                    wait: (delay, bounds) =>
                    {
                        calls.Add("delay");
                        Equal(CaptureStartDelay.ThreeSeconds, delay);
                        Equal(reopened.Bounds, bounds);
                        return Task.FromResult(CaptureDelayResult.Ready);
                    },
                    takeWindow: (target, current, isolated, clientOnly) =>
                    {
                        calls.Add("take");
                        Equal(reopened, target);
                        Check(isolated && !clientOnly && current.IncludeCursor, "全体のWGC指定またはカーソル設定を失った");
                        using var preview = new Bitmap(reopened.Bounds.Width, reopened.Bounds.Height);
                        using (var graphics = Graphics.FromImage(preview)) graphics.Clear(Color.Blue);
                        preview.SetPixel(0, 0, Color.Red);
                        preview.SetPixel(preview.Width - 1, preview.Height - 1, Color.Lime);
                        return Task.FromResult(new WindowReplayFrame(new Bitmap(preview), target.Bounds, null, target.Title,
                            new CaptureReplaySource.Windows([target], true, false, true)));
                    }));
            Check(exit == 0, error ?? "CLIで出力できなかった");
            Equal("read,pick,delay,take", string.Join(',', calls));
            using var saved = new Bitmap(Path.Combine(directory, "再起動後_fixture.exe.png"));
            Equal(reopened.Bounds.Size, saved.Size);
            Equal(Color.Red.ToArgb(), saved.GetPixel(0, 0).ToArgb());
            Equal(Color.Blue.ToArgb(), saved.GetPixel(1, 1).ToArgb());
            Equal(Color.Lime.ToArgb(), saved.GetPixel(saved.Width - 1, saved.Height - 1).ToArgb());
        })));

        Run("アプリ指定は一件を自動選択し、該当なし・選択取消・待機取消では撮影しない", () => RunOutputTask(async () =>
        {
            var delayed = preset with { StartDelay = CaptureStartDelay.FiveSeconds };
            var options = new CaptureOptions(CaptureMode.Application, CaptureIntent.Screenshot, OutputDestination.File,
                InitialInputPreset: delayed) { EnableStartDelay = true };
            var cancel = await CaptureSession.SelectApplicationAsync(options, () => windows, _ => null,
                wait: (_, _) => throw new InvalidOperationException("選択取消後に待機した"),
                takeWindow: (_, _, _, _) => throw new InvalidOperationException("選択取消後に撮影した"));
            using (cancel) Equal<CaptureSelection?>(null, cancel.Selection);
            var delayCancel = await CaptureSession.SelectApplicationAsync(options, () => [windows[1], windows[2]],
                _ => throw new InvalidOperationException("一致一件で選択画面を開いた"),
                wait: (_, _) => Task.FromResult(CaptureDelayResult.Cancelled),
                takeWindow: (_, _, _, _) => throw new InvalidOperationException("待機取消後に撮影した"));
            using (delayCancel) Equal<CaptureSelection?>(null, delayCancel.Selection);
            using var timed = await CaptureSession.SelectApplicationAsync(options with { SelectionOnly = true }, () => [windows[1]],
                wait: (_, _) => throw new InvalidOperationException("予約対象の確定時に待機した"),
                takeWindow: (_, _, _, _) => throw new InvalidOperationException("予約対象の確定時に撮影した"));
            var replay = (CaptureReplaySource.Windows)timed.Selection!.ReplaySource!;
            Check(replay.Isolated && !replay.ClientAreaOnly, "予約でウィンドウ全体のWGC指定を失った");
            Equal(reopened, replay.Targets.Single());
            try
            {
                using var _ = await CaptureSession.SelectApplicationAsync(options, () => [windows[2]]);
                throw new InvalidOperationException("対象なしで例外にならなかった");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("対象アプリを起動", StringComparison.Ordinal)) { }
        }));
    }
}

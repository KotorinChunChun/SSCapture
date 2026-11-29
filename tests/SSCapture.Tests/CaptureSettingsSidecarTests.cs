using System.Text.Json;
using SSCapture.Capture;
using SSCapture.Services;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void CaptureSettingsSidecarTests()
    {
        Run("撮影時の設定JSON単独の即時出力・再撮影時の名前衝突・秘密情報の除外", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var input = new SavedRegion { Id = "input-id", Name = "登録範囲", Bounds = new(1, 2, 3, 4) };
            var preset = new CapturePreset { Id = "output-id", Name = "設定出力", Destination = OutputDestination.SettingsJson,
                SaveDirectory = directory, MetadataMode = CaptureMetadataMode.Both, WhitePaddingPixels = 3 };
            var settings = ResolvedPresetCapture.ApplySettings(new AppSettings(), input, preset) with
                {
                    RunAsAdministrator = true, OneOcrDirectory = "private-ocr-folder",
                    ImageEditorArguments = "https://example.invalid/?secret=example-secret",
                    NotificationApplicationId = "private-notification-app", IncludeCursor = true
                };
            var capturedAt = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(9));
            var actual = new Rectangle(-20, 40, 10, 8);
            using var image = new Bitmap(actual.Width, actual.Height);
            int delivered = 0;
            using var router = new OutputRouter(Path.Combine(directory, "work"), _ => throw new InvalidOperationException("unexpected clipboard"));
            await InstantCapture.DeliverAsync(image, settings, capturedAt, router, captureBounds: actual, onDelivered: () => delivered++);
            await InstantCapture.DeliverAsync(image, settings, capturedAt, router, captureBounds: actual, onDelivered: () => delivered++);
            Equal(2, delivered);
            string[] paths = Directory.GetFiles(directory);
            Equal(2, paths.Length);
            Check(paths.All(path => path.EndsWith(".settings.json", StringComparison.Ordinal)), "設定JSON以外を生成した");
            string raw = File.ReadAllText(paths[0]);
            using var doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;
            Equal("input-id", root.GetProperty("inputPreset").GetProperty("id").GetString());
            Equal("登録範囲", root.GetProperty("inputPreset").GetProperty("name").GetString());
            Equal("output-id", root.GetProperty("outputPreset").GetProperty("id").GetString());
            Equal("設定出力", root.GetProperty("outputPreset").GetProperty("name").GetString());
            Equal("SettingsJson", root.GetProperty("output").GetProperty("destinations").GetString());
            Equal("None", root.GetProperty("output").GetProperty("metadataMode").GetString());
            JsonElement selection = root.GetProperty("selection");
            Equal(-20, selection.GetProperty("captureBounds").GetProperty("x").GetInt32());
            Equal(10, selection.GetProperty("captureBounds").GetProperty("width").GetInt32());
            Equal(16, selection.GetProperty("outputSize").GetProperty("width").GetInt32());
            Check(selection.GetProperty("includeCursor").GetBoolean(), "一時変更が反映されていない");
            foreach (string excluded in new[] { "example.invalid", "example-secret", "private-ocr-folder", "private-notification-app", "runAsAdministrator", "savedRegions", "capturePresets" })
                Check(!raw.Contains(excluded, StringComparison.OrdinalIgnoreCase), "撮影外情報を出力した");
        })));
        Run("撮影情報JSONと設定JSONを併用し、切り抜き・命名時の変更を記録", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            using var image = new Bitmap(10, 10);
            var settings = new AppSettings { SaveDirectory = directory, MetadataMode = CaptureMetadataMode.Json,
                WindowCrop = new(1, 2, 3, 1), OcrSeparator = "_" };
            var capturedAt = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(9));
            var name = new FileNamePlan("named.{ext}", capturedAt, CaptureIntent.Screenshot);
            var source = new CaptureReplaySource.Windows([], true, false, true);
            using var router = new OutputRouter(Path.Combine(directory, "work"), launch: _ => { });
            await router.ScreenshotAsync(image, OutputDestination.File | OutputDestination.SettingsJson, settings,
                captureBounds: new(-20, 40, 10, 10), replaySource: source, metadata: SampleMetadata(),
                requestFileName: () => Task.FromResult<ScreenshotFileName?>(new(null, name, true, "-")));
            Check(File.Exists(Path.Combine(directory, "named.png")) && File.Exists(Path.Combine(directory, "named.json")), "画像または撮影情報がない");
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "named.settings.json")));
            JsonElement selection = doc.RootElement.GetProperty("selection");
            Equal(-20, selection.GetProperty("selectedBounds").GetProperty("x").GetInt32());
            Equal(-17, selection.GetProperty("captureBounds").GetProperty("x").GetInt32());
            Equal(6, selection.GetProperty("captureBounds").GetProperty("width").GetInt32());
            JsonElement output = doc.RootElement.GetProperty("output");
            Equal("named.{ext}", output.GetProperty("fileNamePattern").GetString());
            Equal("-", output.GetProperty("ocrSeparator").GetString());
            Check(output.GetProperty("openFolderAfterSave").GetBoolean(), "命名時の保存後動作を記録していない");
        })));
        Run("設定JSONの失敗後は成功済みのコピーを繰り返さず再実行", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            string blocked = Path.Combine(directory, "blocked");
            File.WriteAllText(blocked, "fixture");
            CaptureDelivery? delivery = null;
            int copies = 0;
            using var image = new Bitmap(10, 10);
            using var router = new OutputRouter(Path.Combine(directory, "work"),
                _ => { copies++; return Task.CompletedTask; }, delivered: result =>
                {
                    delivery = result;
                    result.NotificationImage?.Dispose();
                });
            try
            {
                await router.ScreenshotAsync(image, OutputDestination.Clipboard | OutputDestination.SettingsJson, new AppSettings { SaveDirectory = blocked });
            }
            catch (IOException) { }
            Equal(OutputDestination.Clipboard, delivery!.Completed);
            Equal(OutputDestination.SettingsJson, delivery.Failed);
            Check(router.HasPendingRetry, "設定JSONの再実行ができない");
            File.Delete(blocked);
            await router.RetryFailedAsync();
            Equal(1, copies);
            Equal(1, Directory.GetFiles(blocked, "*.settings.json").Length);
            Check(!router.HasPendingRetry, "成功した出力の再実行が残っている");
        })));
        Run("録画ファイルと設定JSONを併用し、実範囲・出力寸法・録音設定を記録", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var bounds = new Rectangle(-60, 10, 101, 51);
            var settings = new AppSettings { SaveDirectory = directory, RecordSystemAudio = true, RecordMicrophone = true,
                MicrophoneDeviceId = "private-microphone" };
            string source = Path.Combine(directory, "source.mp4");
            File.WriteAllBytes(source, [1, 2, 3]);
            using var router = new OutputRouter(Path.Combine(directory, "work"));
            await router.RecordingAsync(source, OutputDestination.File | OutputDestination.SettingsJson, settings,
                fileName: "recording.mp4", captureBounds: bounds);
            Check(File.ReadAllBytes(Path.Combine(directory, "recording.mp4")).AsSpan().SequenceEqual(File.ReadAllBytes(source)), "録画の複製が不正");
            string raw = File.ReadAllText(Path.Combine(directory, "recording.settings.json"));
            using var doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;
            Equal("Recording", root.GetProperty("intent").GetString());
            JsonElement selection = root.GetProperty("selection");
            Equal(51, selection.GetProperty("captureBounds").GetProperty("height").GetInt32());
            Equal(52, selection.GetProperty("outputSize").GetProperty("height").GetInt32());
            JsonElement audio = root.GetProperty("recording");
            Check(audio.GetProperty("recordSystemAudio").GetBoolean() && audio.GetProperty("recordMicrophone").GetBoolean(), "実効録音設定がない");
            Check(!raw.Contains("private-microphone", StringComparison.Ordinal), "マイクの識別子を出力した");
        })));
        Run("設定JSON単独のプリセット編集・保存フォルダ・設定転送", () => WithOutputDirectory(directory =>
        {
            var settings = (new AppSettings { SaveDirectory = directory }).EnsurePresets();
            using var form = NewSettings(settings);
            var checkbox = (CheckBox)form.Controls.Find("SettingsJsonOutput", true).Single();
            var editor = (SSCapture.UI.CapturePresetEditor)form.Controls.Find("CapturePresetEditor", true).Single();
            var destinationFolder = (TextBox)editor.Controls.Find("SaveDirectory", true).Single();
            Check(!checkbox.Checked, "初期値がON");
            foreach (string name in new[] { "ClipboardOutput", "FileOutput", "ExternalOutput", "PinnedOutput" })
                ((CheckBox)editor.Controls.Find(name, true).Single()).Checked = false;
            Check(!destinationFolder.Enabled, "保存先の指定が不要な出力で編集できる");
            checkbox.Checked = true;
            Check(destinationFolder.Enabled, "設定JSON単独の保存先を指定できない");
            destinationFolder.Text = directory;
            editor.StoreCurrent();
            var preset = editor.Presets.Single(p => p.IsDefault);
            Equal(OutputDestination.SettingsJson, preset.Destination);
            var saved = JsonSerializer.Serialize(preset.Apply(settings with { CapturePresets = editor.Presets }), SettingsStore.Options);
            using var doc = JsonDocument.Parse(saved);
            var restored = SettingsStore.ReadSettings(doc.RootElement);
            Equal(OutputDestination.SettingsJson, restored.CapturePresets.Single(p => p.IsDefault).Destination);
            PaddingRejected(() => (preset with { SaveDirectory = "relative" }).Validate());
            form.SelectCategory("出力プリセット");
            form.Size = form.MinimumSize;
            _ = form.Handle;
            foreach (var child in Descendants(form)) _ = child.Handle;
            LayoutTree(form);
            Check(checkbox.Parent!.ClientRectangle.Contains(checkbox.Bounds), "最小サイズで設定JSONのチェック欄が見切れる");
        }));
    }
}

using SSCapture.Capture;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void MonitorPresetTests()
    {
        var left = new ActiveCaptureMonitor(1, @"\\.\DISPLAY1", "DELL U2723QE", new(-30, 40, 30, 20), true,
            @"MONITOR\DEL1234", @"DISPLAY\DEL1234\5&123&0&UID1");
        var right = new ActiveCaptureMonitor(2, @"\\.\DISPLAY2", "DELL U2723QE", new(0, 0, 40, 24), false,
            left.HardwareId, @"DISPLAY\DEL1234\5&123&0&UID2");
        var fallback = new ActiveCaptureMonitor(3, @"\\.\DISPLAY3", "画面3", new(40, 0, 30, 18), false);
        var byNumber = new MonitorCaptureTarget(1);
        var byHardware = new MonitorCaptureTarget(null, left.HardwareId, left.InstanceId);
        var preset = SavedRegion.FromSettings("資料用", new AppSettings()) with
        {
            Id = "fixture-monitor", Mode = CaptureMode.Monitor, Monitor = byNumber
        };

        Run("モニター番号は主画面変更に追従し、HWIDとインスタンスの組は同型機を区別", () =>
        {
            Equal(left, byNumber.Resolve([left, right]));
            var promoted = right with { Number = 1, IsPrimary = true };
            var demoted = left with { Number = 2, IsPrimary = false, DeviceName = @"\\.\DISPLAY4", Bounds = new(40, -20, 36, 22) };
            Equal(promoted, byNumber.Resolve([promoted, demoted]));
            Equal(demoted, byHardware.Resolve([promoted, demoted]));
            Equal(demoted, MonitorCaptureTarget.ResolveOriginal(left, [promoted, demoted]));
            foreach (ActiveCaptureMonitor[] disconnected in new[] { new[] { promoted }, new[] { demoted, demoted with { Number = 3 } } })
            {
                try { _ = byHardware.Resolve(disconnected); }
                catch (InvalidOperationException ex) when (ex.Message.Contains("対象モニター", StringComparison.Ordinal)) { continue; }
                throw new InvalidOperationException("切断または曖昧な機器から対象を推定した");
            }
            CaptureCommandReject(() => new MonitorCaptureTarget(null, left.HardwareId).Validate());
            CaptureCommandReject(() => new MonitorCaptureTarget(1, left.HardwareId, left.InstanceId).Validate());
        });

        Run("モニターインターフェースから完全なインスタンスIDとEDIDの機種名を得る", () =>
        {
            Equal(left.InstanceId, MonitorCaptureTarget.ParseInstanceId(
                @"\\?\DISPLAY#DEL1234#5&123&0&UID1#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}"));
            Equal<string?>(null, MonitorCaptureTarget.ParseInstanceId(@"\\?\DISPLAY#DEL1234#BAD"));
            byte[] edid = new byte[128];
            for (int index = 1; index < 7; index++) edid[index] = 0xff;
            edid[57] = 0xfc;
            System.Text.Encoding.ASCII.GetBytes("DELL U2723QE\n").CopyTo(edid, 59);
            Equal(left.ModelName, MonitorCaptureTarget.ReadEdidName(edid));
            edid[57] = 0xff;
            Equal<string?>(null, MonitorCaptureTarget.ReadEdidName(edid));
        });

        Run("番号とHWIDの両選択画面で機種・解像度・主画面・完全なIDを照合してコピー", () =>
        {
            foreach (bool hardware in new[] { false, true })
            {
                List<string> copied = [];
                using var picker = new MonitorCapturePicker([left, right, fallback], hardware, copied.Add);
                var list = (ListBox)picker.Controls.Find("CaptureMonitorCandidates", true).Single();
                var confirm = (Button)picker.Controls.Find("ConfirmMonitorCapture", true).Single();
                string label = list.GetItemText(left) ?? "";
                foreach (string expected in new[] { "画面1", left.ModelName, "30×20", "主画面", left.HardwareId! })
                    Check(label.Contains(expected, StringComparison.Ordinal), "モニター候補の情報不足: " + expected);
                list.SelectedIndex = 0;
                Equal(left, picker.SelectedMonitor);
                Equal(left.HardwareId, picker.Controls.Find("MonitorHardwareId", true).Single().Text);
                Equal(left.InstanceId, picker.Controls.Find("MonitorInstanceId", true).Single().Text);
                CaptureCommandClick(picker, "CopyMonitorHardwareId");
                CaptureCommandClick(picker, "CopyMonitorInstanceId");
                Check(copied.SequenceEqual([left.HardwareId!, left.InstanceId!]), "コピーしたIDが省略または変形された");
                list.SelectedIndex = 2;
                // フォームを開かずにローカルなEnabled状態だけを調べる。
                Equal(!hardware, confirm.Enabled);
            }
        });

        Run("取得条件のモニター選択では番号とHWIDの指定を別々に保存できる", () =>
        {
            var settings = CaptureCommandSettings();
            var displays = new DisplayLayout("fixture-display", "DISPLAY1", new(0, 0, 1600, 900), 96, 96);
            SavedRegion original = settings.SavedRegions.Single(p => p.IsDefault);
            SavedRegion? saved = null;
            using var form = new RegionManagerForm(settings.SavedRegions, null, _ => Task.FromResult<Rectangle?>(null),
                regions => { saved = regions.Single(p => p.Id == original.Id); return null; },
                () => [displays], profileSettings: settings, monitorDisplays: () => [left, right],
                pickMonitor: (_, candidates, hardware) => candidates[hardware ? 1 : 0]);
            form.EnableAutoSave();
            var mode = (ComboBox)form.Controls.Find("CaptureMode", true).Single();
            Equal("モニター全体", (string)mode.Items[(int)CaptureMode.Monitor]!);
            mode.SelectedIndex = (int)CaptureMode.Monitor;
            Check(saved is null, "対象が未選択の変更を自動保存した");
            CaptureCommandClick(form, "SelectMonitorByNumber");
            Equal(CaptureMode.Monitor, saved?.Mode);
            Equal(new MonitorCaptureTarget(1), saved?.Monitor);
            CaptureCommandClick(form, "SelectMonitorByHardwareId");
            Equal(new MonitorCaptureTarget(null, right.HardwareId, right.InstanceId), saved?.Monitor);
            Equal(original.Id, saved?.Id);
            Check(form.Controls.Find("InputMonitorSummary", true).Single().Text.Contains(right.ModelName, StringComparison.Ordinal),
                "選んだモニターの機種名が入力プリセットに表示されない");
        });

        Run("モニター入力CLIは番号とHWIDの機種名を標準保存名に使い、再撮影には機器を記録", () =>
            WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var defaults = CaptureCommandSettings();
            var outputPreset = defaults.CapturePresets.Single(p => p.IsDefault) with
            {
                Destination = OutputDestination.File, SaveDirectory = directory, FileNamePattern = FileNamePattern.Default,
                OpenFolderAfterSave = false, MetadataMode = CaptureMetadataMode.None
            };
            var namedOther = right with { ModelName = "DISPLAY/OTHER" };
            foreach (var (input, expected) in new[] { (preset, namedOther), (preset with { Monitor = byHardware }, left) })
            {
                var effective = defaults with { SavedRegions = [.. defaults.SavedRegions, input],
                    CapturePresets = defaults.CapturePresets.Select(p => p.IsDefault ? outputPreset : p).ToArray() };
                var command = CaptureCommandLine.Resolve(CaptureCommandLine.Parse(["--capture-preset", "--input-preset", input.Id]), effective);
                LastCaptureRecipe? last = null;
                using var output = new OutputRouter(Path.Combine(directory, "work"), readDisplays: () => [],
                    readCaptureLayout: () => throw new InvalidOperationException("モニターの再撮影に別の列挙を使った"),
                    captureSucceeded: (_, recipe) => last = recipe);
                var changed = namedOther with { Number = 1, IsPrimary = true };
                var shifted = left with { Number = 2, IsPrimary = false };
                string? error = null;
                int result = await CaptureCommandRunner.ExecuteAsync(command, output,
                    report: (message, failed) => { if (failed) error = message; },
                    select: options => CaptureSession.SelectMonitorAsync(options,
                        readDisplays: () => [changed, shifted, fallback],
                        take: (bounds, settings) =>
                        {
                            Equal(expected.Bounds, bounds);
                            Equal(MonitorCaptureTarget.StandardFileNamePattern, settings.FileNamePattern);
                            var image = new Bitmap(bounds.Width, bounds.Height);
                            using var graphics = Graphics.FromImage(image);
                            graphics.Clear(input.Monitor == byNumber ? Color.Blue : Color.Orange);
                            return Task.FromResult<(Bitmap, CaptureMetadata?)>((image, null));
                        }));
                Check(result == 0, error ?? "モニターCLIの出力に失敗");
                Equal(expected.InstanceId, last?.MonitorPreset?.InstanceId);
                Equal(input.Name, last?.Settings.CaptureInputPreset?.Name);
                string title = expected.ModelName.Replace("/", "", StringComparison.Ordinal);
                string path = Directory.GetFiles(directory, "*.png").Single(file => Path.GetFileName(file).Contains(title, StringComparison.Ordinal));
                using var saved = new Bitmap(path);
                Equal(expected.Bounds.Size, saved.Size);
                Equal((input.Monitor == byNumber ? Color.Blue : Color.Orange).ToArgb(), saved.GetPixel(0, 0).ToArgb());
            }
        })));

        Run("モニター撮影は旧出力・カスタム命名を維持し、欠落や遅延中の切断で別画面を撮影しない", () =>
            RunOutputTask(async () =>
        {
            var destination = OutputDestination.File | OutputDestination.ExternalApp | OutputDestination.Pinned;
            var settings = new AppSettings { DefaultDestination = destination };
            var options = new CaptureOptions(CaptureMode.Monitor, CaptureIntent.Screenshot, destination,
                OutputSettings: settings, InitialInputPreset: preset with { Monitor = new(3) });
            Equal(OutputDestination.File, InstantCapture.LegacyDestinations(destination));
            Equal(FileNamePattern.Default, settings.FileNamePattern);
            using var custom = await CaptureSession.SelectMonitorAsync(options with
            {
                OutputSettings = settings with { FileNamePattern = "custom_{apptitle}.{ext}" }, SelectionOnly = true
            }, () => [fallback]);
            Equal("custom_{apptitle}.{ext}", custom.OutputSettings!.FileNamePattern);
            Equal("custom_画面3.png", FileNamePattern.Expand(custom.OutputSettings.FileNamePattern, DateTimeOffset.Now,
                CaptureIntent.Screenshot, window: custom.Selection!.NamingWindow));
            int enumerations = 0;
            try
            {
                using var _ = await CaptureSession.SelectMonitorAsync(options with
                {
                    InitialInputPreset = preset with { StartDelay = CaptureStartDelay.ThreeSeconds }, EnableStartDelay = true
                }, () => ++enumerations == 1 ? [left] : [right with { Number = 1 }],
                    take: (_, _) => throw new InvalidOperationException("切断後に別のモニターを撮影した"),
                    wait: (_, bounds) =>
                    {
                        Equal(left.Bounds, bounds);
                        return Task.FromResult(CaptureDelayResult.Ready);
                    });
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("対象モニター", StringComparison.Ordinal))
            {
                Equal(2, enumerations);
                return;
            }
            throw new InvalidOperationException("遅延中のモニター切断を検出しなかった");
        }));

        Run("同じ機種名・時刻のモニター出力は採番して画像を保持", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var settings = MonitorCaptureTarget.ApplyNaming(new AppSettings
            {
                DefaultDestination = OutputDestination.File, SaveDirectory = directory,
                OpenFolderAfterSave = false, MetadataMode = CaptureMetadataMode.None
            });
            var at = new DateTimeOffset(2026, 11, 29, 14, 30, 25, TimeSpan.Zero);
            using var output = new OutputRouter(Path.Combine(directory, "work"), readDisplays: () => []);
            foreach (var (display, color) in new[] { (left, Color.Red), (right, Color.Blue) })
            {
                using var image = new Bitmap(display.Bounds.Width, display.Bounds.Height);
                using (var graphics = Graphics.FromImage(image)) graphics.Clear(color);
                await InstantCapture.DeliverAsync(image, settings, at, output, captureBounds: display.Bounds,
                    replaySource: new CaptureReplaySource.MonitorPreset(display), namingWindow: display.NamingWindow);
            }
            using var first = new Bitmap(Path.Combine(directory, "20261129_143025_DELL U2723QE.png"));
            using var second = new Bitmap(Path.Combine(directory, "20261129_143025_DELL U2723QE_0001.png"));
            Equal(Color.Red.ToArgb(), first.GetPixel(0, 0).ToArgb());
            Equal(Color.Blue.ToArgb(), second.GetPixel(0, 0).ToArgb());
        })));
    }
}

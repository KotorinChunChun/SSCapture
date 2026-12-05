using System.Drawing.Imaging;
using SSCapture.Capture;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    static partial void ScreenshotPaddingTests()
    {
        Run("白余白0pxは元の寸法・画素・透過を保持する独立画像", () =>
        {
            using var source = PaddingSource();
            using var result = ScreenshotPadding.Apply(source, 0);
            Equal(source.Size, result.Size);
            Check(!ReferenceEquals(source, result), "元画像を返却した");
            AssertPadding(source, result, 0);
            result.SetPixel(0, 0, Color.Blue);
            Equal(Color.Red.ToArgb(), source.GetPixel(0, 0).ToArgb());
        });
        Run("白余白は上下左右同じ物理pxを外側だけへ追加し元画像を変えない", () =>
        {
            using var source = PaddingSource();
            foreach (int pixels in new[] { 1, 2, 17 })
            {
                using var result = ScreenshotPadding.Apply(source, pixels);
                AssertPadding(source, result, pixels);
            }
            Equal(new Size(3, 2), source.Size);
            Equal(Color.Red.ToArgb(), source.GetPixel(0, 0).ToArgb());
        });
        Run("白余白は24bit画像にも同じ幅で追加", () =>
        {
            using var source = new Bitmap(1, 1, PixelFormat.Format24bppRgb);
            source.SetPixel(0, 0, Color.Lime);
            using var result = ScreenshotPadding.Apply(source, 1);
            AssertPadding(source, result, 1);
        });
        Run("白余白の寸法上限は割当て前に検査し0pxに新たな制約を加えない", () =>
        {
            Equal(new Size(32768, 3), ScreenshotPadding.OutputSize(new Size(32766, 1), 1));
            Equal(new Size(10000, 10000), ScreenshotPadding.OutputSize(new Size(9998, 9998), 1));
            Equal(new Size(8193, 8193), ScreenshotPadding.OutputSize(new Size(1, 1), 4096));
            Equal(new Size(50000, 50000), ScreenshotPadding.OutputSize(new Size(50000, 50000), 0));
            foreach (var (size, pixels) in new[] { (new Size(1, 1), -1), (new Size(1, 1), 4097),
                (new Size(32767, 1), 1), (new Size(9999, 9998), 1), (new Size(int.MaxValue, 1), 1), (Size.Empty, 1) })
                PaddingRejected(() => ScreenshotPadding.OutputSize(size, pixels));
        });
        Run("白余白は旧設定で0px・保存と再読込で同じ値", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            File.WriteAllText(path, "{}");
            Equal(0, store.Load(out var warning).ScreenshotPaddingPixels);
            Equal<string?>(null, warning);
            foreach (int pixels in new[] { 0, 1, 20, 4096 })
            {
                var settings = new AppSettings { ScreenshotPaddingPixels = pixels };
                store.Save(settings);
                SettingsEqual(settings, store.Load(out warning));
                Equal<string?>(null, warning);
            }
        }));
        Run("白余白の不正設定を拒否し元の設定ファイルは保持", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            foreach (int pixels in new[] { -1, 4097, int.MaxValue })
                PaddingRejected(() => new AppSettings { ScreenshotPaddingPixels = pixels }.Validate());
            foreach (string value in new[] { "-1", "4097", "1.5", "null", "\"20\"" })
            {
                string json = "{\"ScreenshotPaddingPixels\":" + value + "}";
                File.WriteAllText(path, json);
                Equal(0, store.Load(out var warning).ScreenshotPaddingPixels);
                Check(!string.IsNullOrEmpty(warning), "不正余白設定の警告がない");
                Equal(json, File.ReadAllText(path));
            }
        }));
        Run("出力プリセットの白い余白は整数pxで保存し空欄で旧設定を引き継ぐ", () =>
        {
            AppSettings? saved = null;
            using var form = new SettingsForm(new AppSettings { ScreenshotPaddingPixels = 12 }, next => { saved = next; return null; }, _ => { }, () => []);
            var input = (NumericUpDown)form.Controls.Find("WhitePaddingPixels", true).Single();
            var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();
            Equal("基本", tabs.TabPages[0].Text);
            Check(tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "出力プリセット").Contains(input), "余白欄が出力プリセットにない");
            Equal("", input.Text);
            foreach (int pixels in new[] { 0, 20, 4096 })
            {
                input.Text = pixels.ToString(System.Globalization.CultureInfo.InvariantCulture);
                ConsolidationClick(form, "StoreCapturePreset");
                Equal(pixels, saved!.ScreenshotPaddingPixels);
            }
            input.Text = "4097";
            ConsolidationClick(form, "StoreCapturePreset");
            Equal(4096, saved!.ScreenshotPaddingPixels);
            input.Text = "";
            ConsolidationClick(form, "StoreCapturePreset");
            Equal(12, saved!.ScreenshotPaddingPixels);
            form.SelectCategory("出力プリセット");
            form.Size = form.MinimumSize;
            _ = form.Handle; foreach (var child in Descendants(form)) _ = child.Handle;
            LayoutTree(form);
            Check(input.Height >= 24 && input.Parent!.ClientRectangle.Contains(input.Bounds), "余白欄が見切れる");
            var padding = (TableLayoutPanel)input.Parent!;
            var basic = (TableLayoutPanel)padding.Parent!;
            Equal(6, basic.GetRow(padding));
            form.Height += 500;
            LayoutTree(form);
            var label = basic.GetControlFromPosition(0, basic.GetRow(padding))!;
            Check(Math.Abs(label.Top + label.Height / 2 - (padding.Top + input.Top + input.Height / 2)) <= 8,
                "画面を高くすると余白ラベルと入力欄が離れる");
        });
        Run("切り抜き後に各辺へ指定色を加え、両減色モードで余白色を保持する", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            var chosen = Color.FromArgb(91, 203, 142);
            using var source = new Bitmap(640, 480);
            using (var graphics = Graphics.FromImage(source))
            {
                for (int x = 0; x < source.Width; x++)
                {
                    using var pen = new Pen(Color.FromArgb(16 + x % 240, x / 3 % 256, x / 5 % 256));
                    graphics.DrawLine(pen, x, 0, x, source.Height);
                }
            }
            var preset = new CapturePreset { Name = "色付き余白", WhitePaddingPixels = 5,
                PaddingColorArgb = chosen.ToArgb(), WindowCrop = new(10, 20, 30, 40) };
            var legacy = (preset with { PaddingColorArgb = null }).Apply(OutputSettings(directory));
            Equal(Color.White.ToArgb(), ScreenshotPadding.ResolveColor(legacy.ScreenshotPaddingColorArgb).ToArgb());
            var replay = new CaptureReplaySource.Windows([], true, false, true);
            foreach (var depth in Enum.GetValues<ScreenshotColorDepth>())
            {
                var settings = (preset with { ColorDepth = depth }).Apply(OutputSettings(directory));
                bool copied = false;
                using var router = new OutputRouter(Path.Combine(directory, "work"), image =>
                {
                    Equal(new Size(580, 460), image.Size);
                    Equal(chosen.ToArgb(), image.GetPixel(4, 230).ToArgb());
                    Equal(chosen.ToArgb(), image.GetPixel(575, 230).ToArgb());
                    Equal(chosen.ToArgb(), image.GetPixel(290, 4).ToArgb());
                    Equal(chosen.ToArgb(), image.GetPixel(290, 455).ToArgb());
                    if (depth == ScreenshotColorDepth.Original)
                        Equal(source.GetPixel(30, 10).ToArgb(), image.GetPixel(5, 5).ToArgb());
                    copied = true;
                    return Task.CompletedTask;
                });
                await router.ScreenshotAsync(source, OutputDestination.Clipboard, settings, replaySource: replay);
                Check(copied, "画像が出力されない");
            }
        })));
        Run("切り抜き欄は模式図の上下左右に並び、拡大しても余白欄と重ならない", () =>
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            {
                using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => []);
                form.SelectCategory("出力プリセット");
                form.Size = form.MinimumSize;
                _ = form.Handle;
                foreach (Control child in Descendants(form)) _ = child.Handle;
                if (scale != 1) form.Scale(new SizeF(scale, scale));
                LayoutTree(form);
                Control Find(string name) => form.Controls.Find(name, true).Single();
                Rectangle Area(string name)
                {
                    Control field = Find(name);
                    return new Rectangle(field.PointToScreen(Point.Empty), field.ClientSize);
                }
                var diagram = Area("WindowCropDiagram");
                var top = Area("WindowCropTop");
                var bottom = Area("WindowCropBottom");
                var left = Area("WindowCropLeft");
                var right = Area("WindowCropRight");
                var width = Area("WhitePaddingPixels");
                var color = Area("PaddingColor");
                Check(top.Bottom <= diagram.Top && bottom.Top >= diagram.Bottom, $"{scale}: 切り抜きの上下がずれている");
                Check(left.Right <= diagram.Left && right.Left >= diagram.Right, $"{scale}: 切り抜きの左右がずれている");
                Check(Math.Abs(top.Left + top.Width / 2 - (diagram.Left + diagram.Width / 2)) <= 3 &&
                    Math.Abs(bottom.Left + bottom.Width / 2 - (diagram.Left + diagram.Width / 2)) <= 3, $"{scale}: 上下の中心がずれている");
                Check(width.Top >= bottom.Bottom && width.Right <= color.Left && Math.Abs(width.Width - color.Width) <= 5,
                    $"{scale}: 余白入力欄が重なるか幅が異なる");
            }
        });
        Run("白余白はコピー・保存・外部アプリ・履歴に共通で適用し撮影座標を変えない", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            using var source = PaddingSource();
            using var history = new CaptureHistory();
            int copies = 0, launches = 0;
            string? savedPath = null;
            var bounds = new Rectangle(-200, 50, source.Width, source.Height);
            var settings = OutputSettings(directory) with { ScreenshotPaddingPixels = 2, ImageEditorPath = CreateFakeEditor(directory) };
            var router = new OutputRouter(Path.Combine(directory, "work"), image =>
            {
                AssertPadding(source, image, 2); copies++;
                return Task.CompletedTask;
            }, launch: start =>
            {
                savedPath = start.ArgumentList.Single();
                using var image = new Bitmap(savedPath);
                AssertPadding(source, image, 2); launches++;
            }, capturedWithBounds: (image, path, time, area) => history.Add(image, path, time, area));
            await router.ScreenshotAsync(source, OutputDestination.Clipboard | OutputDestination.File | OutputDestination.ExternalApp, settings, captureBounds: bounds);
            Equal(1, copies); Equal(1, launches); Equal(1, history.Entries.Count);
            Equal<Rectangle?>(bounds, history.Entries[0].CaptureBounds);
            Equal(savedPath, history.Entries[0].SavedPath);
            using var fromHistory = history.CloneImage(history.Entries[0].Id);
            AssertPadding(source, fromHistory!, 2);
            using var fromFile = new Bitmap(savedPath!);
            AssertPadding(source, fromFile, 2);
            Equal(new Size(3, 2), source.Size);
        })));
        Run("ファイル未保存でも外部アプリへ白余白付き画像を渡せる", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            using var source = PaddingSource();
            int launches = 0;
            var settings = OutputSettings(directory) with { ScreenshotPaddingPixels = 1, ImageEditorPath = CreateFakeEditor(directory) };
            var router = new OutputRouter(Path.Combine(directory, "work"), launch: start =>
            {
                using var image = new Bitmap(start.ArgumentList.Single());
                AssertPadding(source, image, 1); launches++;
            });
            await router.ScreenshotAsync(source, OutputDestination.ExternalApp, settings);
            Equal(1, launches);
            Check(!Directory.Exists(settings.SaveDirectory), "ファイル保存OFFなのに保存先を作った");
        })));
        Run("余白込みの画像が上限を超える場合は出力や履歴更新より前に拒否", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            using var source = new Bitmap(10000, 1);
            int copies = 0, histories = 0;
            var settings = OutputSettings(directory) with { ScreenshotPaddingPixels = 4096 };
            var router = new OutputRouter(Path.Combine(directory, "work"), _ => { copies++; return Task.CompletedTask; },
                captured: (_, _, _) => histories++);
            bool rejected = false;
            try { await router.ScreenshotAsync(source, OutputDestination.Clipboard | OutputDestination.File, settings); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "巨大な余白画像を受理した");
            Equal(0, copies); Equal(0, histories);
            Check(!Directory.Exists(settings.SaveDirectory), "拒否前に保存先を作った");
        })));
        Run("静止画の余白設定は録画ファイルの内容を変更しない", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            string source = Path.Combine(directory, "recording.mp4");
            byte[] data = [1, 3, 5, 7];
            File.WriteAllBytes(source, data);
            var settings = OutputSettings(directory) with { ScreenshotPaddingPixels = 4096 };
            var router = new OutputRouter(Path.Combine(directory, "work"));
            await router.RecordingAsync(source, OutputDestination.File, settings, fileName: "saved.mp4");
            Check(data.SequenceEqual(File.ReadAllBytes(Path.Combine(settings.SaveDirectory, "saved.mp4"))), "録画の内容が変わった");
        })));
        Run("履歴画像の外部再送は撮影時の余白を増やさない", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            using var source = PaddingSource();
            using var padded = ScreenshotPadding.Apply(source, 2);
            var settings = OutputSettings(directory) with { ScreenshotPaddingPixels = 0, KeepHistory = false, ImageEditorPath = CreateFakeEditor(directory) };
            int launches = 0;
            var router = new OutputRouter(Path.Combine(directory, "work"), launch: start =>
            {
                using var image = new Bitmap(start.ArgumentList.Single());
                AssertPadding(source, image, 2); launches++;
            });
            await router.ScreenshotAsync(padded, OutputDestination.ExternalApp, settings);
            Equal(1, launches);
        })));
    }

    private static Bitmap PaddingSource()
    {
        var image = new Bitmap(3, 2, PixelFormat.Format32bppArgb);
        image.SetPixel(0, 0, Color.Red);
        image.SetPixel(1, 0, Color.FromArgb(128, 12, 34, 56));
        image.SetPixel(2, 0, Color.FromArgb(0, 0, 0, 0));
        image.SetPixel(0, 1, Color.Blue); image.SetPixel(1, 1, Color.Lime); image.SetPixel(2, 1, Color.Magenta);
        return image;
    }

    private static void AssertPadding(Bitmap source, Bitmap result, int pixels)
    {
        Equal(new Size(source.Width + pixels * 2, source.Height + pixels * 2), result.Size);
        for (int y = 0; y < result.Height; y++)
            for (int x = 0; x < result.Width; x++)
            {
                bool inside = x >= pixels && x < pixels + source.Width && y >= pixels && y < pixels + source.Height;
                int expected = inside ? source.GetPixel(x - pixels, y - pixels).ToArgb() : Color.White.ToArgb();
                Equal(expected, result.GetPixel(x, y).ToArgb());
            }
    }

    private static void PaddingRejected(Action action)
    {
        bool rejected = false;
        try { action(); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "不正な余白を受理した");
    }
}

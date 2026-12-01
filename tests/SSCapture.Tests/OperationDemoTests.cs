using System.Text.RegularExpressions;
using SSCapture.Capture;
using SSCapture.Services;

namespace SSCapture.Tests;

// 操作風景動画の録画は実機の入力が必要で、通常のテストでは実行しない。
// アプリ側の変更で録画が壊れたことに録画の前に気付けるよう、入力を使わない部分をここで確かめる。
internal static partial class Program
{
    private static void OperationDemoTests()
    {
        Run("操作風景動画の録画用設定は現在の検証を通り、録画に必要な値を持つ", () =>
        {
            string captures = Path.Combine(Path.GetTempPath(), "sscapture-operation-demo", "captures");
            AppSettings settings = DemoSettings(captures);
            settings.Validate();
            Check(settings.ShareCapturePresentation, "撮影操作の共有表示がOFFだと録画に何も映らない");
            Check(!settings.PlayCaptureSound && !settings.KeepHistory && !settings.ShowSelectionGuide, "効果音・履歴・画面右下の操作ガイドがOFFになっていない");
            // 全画面ガイド線は初期値のまま映す。掲載ページにも初期値どおり表示していると書いている。
            Equal(new AppSettings().ApplyDefaults().ShowCrosshairGuide, settings.ShowCrosshairGuide);
            Equal(CaptureAnchorCycle.CornersAndCenter, settings.CaptureKeys.SpaceCycle);
            Equal(DemoMagnifierDots, settings.MagnifierDotCount);
            Equal(DemoMagnifierZoom, settings.MagnifierZoom);
            Equal(DemoSnapPixels, settings.GridStepPixels);
            CapturePreset output = settings.CapturePresets.Single(preset => preset.IsDefault);
            Equal("initial-output-file", output.BuiltInKey);
            Equal(captures, output.SaveDirectory);
            SavedRegion fixedRegion = settings.SavedRegions.Single(region => region.Id == DemoFixedPreset);
            Equal(CaptureMode.FixedRegion, fixedRegion.Mode);
            Equal(DemoFixedSize, fixedRegion.Bounds.Size);
            Equal(CaptureMode.Scroll, settings.SavedRegions.Single(region => region.Id == DemoScrollPreset).Mode);
        });

        Run("操作風景動画は1280×720ならモニター全体、1920×1080なら左上とスクロール撮影の右下を録画する", () =>
        {
            Rectangle hd = new(0, 0, 1280, 720);
            Equal((hd, hd), DemoRecordAreas(hd, new(0, 0, 1280, 672)));
            Equal((hd, new Rectangle(640, 312, 1280, 720)), DemoRecordAreas(new(0, 0, 1920, 1080), new(0, 0, 1920, 1032)));
            Equal(null, DemoRecordAreas(new(0, 0, 2560, 1440), new(0, 0, 2560, 1392)));
            Equal(null, DemoRecordAreas(new(1920, 0, 1280, 720), new(1920, 0, 1280, 672)));
        });

        Run("操作風景動画のドラッグ中のキーの場面は、グラフを曜日の文字まで囲う範囲で確定する", () =>
        {
            // 幅と高さが奇数になる軸の範囲でも、囲う範囲は偶数にそろえる。
            Rectangle chart = new(100, 200, 435, 251);
            Rectangle frame = DemoStage.GraphFrame(chart);
            Equal(new Rectangle(86, 186, 464, 298), frame);
            Check(frame.Contains(Rectangle.FromLTRB(chart.Left, chart.Top, chart.Right, chart.Bottom + 28)), "グラフか曜日の文字がはみ出す");
            // Winの場面: 半分の大きさで押したときの縦横比のまま、横・縦へ動かしても端数なく囲う範囲に届く。
            Point start = frame.Location;
            double ratio = (double)(frame.Width / 2) / (frame.Height / 2);
            Equal(start + frame.Size, AspectRatios.ConstrainDrag(start, start + new Size(frame.Width * 3 / 4, frame.Height), ratio, null));
            Equal(start + frame.Size, AspectRatios.ConstrainDrag(start, start + frame.Size, ratio, null));
        });

        Run("操作風景動画の場面は掲載ページと同じ順で、GIFがそろっている", () =>
        {
            string? page = FindOperationVideosPage();
            Check(page is not null, "docs/operation-videos.md が見つからない");
            string[] linked = Regex.Matches(File.ReadAllText(page!), @"images/operations/([a-z0-9-]+)\.gif")
                .Select(match => match.Groups[1].Value).ToArray();
            string[] ids = DemoScenes().Select(scene => scene.Id).ToArray();
            Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
            Equal(string.Join(",", ids), string.Join(",", linked));
            foreach (string id in ids)
                Check(File.Exists(Path.Combine(Path.GetDirectoryName(page!)!, "images", "operations", id + ".gif")), $"{id}.gif がない");
            Check(CompositeScenes.IsSubsetOf(ids), "合成の場面に存在しないIDがある");
        });

        Run("操作風景動画の撮影結果は縮めるか2倍までの整数倍で表示し、縦長は流して見せる", () =>
        {
            Size view = ResultViewport(new Size(1280, 720));
            Equal(new Size(1240, 620), view);
            // 小さい結果（ボタン1つ）は2倍まで。画素を補間しない。
            Equal(new DemoResultView("scale=w=iw*2:h=ih*2:flags=neighbor,", 3), ResultView(new Size(120, 44), view));
            // 2倍にすると収まらない結果は等倍のまま。
            Equal(new DemoResultView("", 3), ResultView(new Size(580, 500), view));
            Equal(new DemoResultView("scale=w=1240:h=620:force_original_aspect_ratio=decrease:flags=lanczos,", 3), ResultView(new Size(1920, 1080), view));
            DemoResultView tall = ResultView(new Size(483, 2747), view);
            Equal(4.5, tall.Seconds);
            Check(tall.Filter.StartsWith("crop=w=iw:h=620:x=0:y='(ih-620)*min(1,max(0,(t-0.6)/3.3))',", StringComparison.Ordinal), tall.Filter);
            // 幅が収まらない縦長は、流さずに縮める。
            Check(ResultView(new Size(1500, 3000), view).Filter.StartsWith("scale=w=1240:h=620:", StringComparison.Ordinal), "幅の広い縦長を流そうとした");
        });
    }

    // テストの実行場所（作業フォルダ、またはビルド出力）から上へたどって掲載ページを探す。
    private static string? FindOperationVideosPage()
    {
        string relative = Path.Combine("docs", "operation-videos.md");
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, relative);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }
}

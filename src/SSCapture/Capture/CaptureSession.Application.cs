using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Capture;

internal static partial class CaptureSession
{
    internal static async Task<CaptureOutcome> SelectApplicationAsync(CaptureOptions options,
        Func<IReadOnlyList<ApplicationCaptureWindow>>? readWindows = null,
        Func<IReadOnlyList<ApplicationCaptureWindow>, CaptureWindow?>? chooseWindow = null,
        Func<CaptureWindow, AppSettings, bool, bool, Task<WindowReplayFrame>>? takeWindow = null,
        Func<CaptureStartDelay, Rectangle?, Task<CaptureDelayResult>>? wait = null)
    {
        if (options.Intent != CaptureIntent.Screenshot)
            throw new InvalidOperationException("アプリ指定は静止画用です。録画には別の入力プリセットを選んでください。");
        if (options.InitialInputPreset is not { Application: { } application } preset)
            throw new InvalidOperationException("入力プリセットの「対象アプリ」で起動中のウィンドウを登録してください。");
        preset.Validate();
        var target = application.PickWindow((readWindows ?? CaptureApplication.ReadWindows)(),
            chooseWindow ?? ApplicationWindowPicker.Pick);
        if (target is null) return new(null, null);

        var delay = options.AllowStartDelay ? preset.StartDelay : CaptureStartDelay.None;
        if (delay != CaptureStartDelay.None &&
            await (wait ?? CaptureDelay.WaitInteractivelyAsync)(delay, target.Bounds) == CaptureDelayResult.Cancelled)
            return new(null, null);

        DateTimeOffset capturedAt = DateTimeOffset.Now;
        var settings = (options.OutputSettings ?? preset.Apply(new AppSettings())) with
        {
            DefaultMode = CaptureMode.Application, FreezeFrame = false, LimitToStartingMonitor = false,
            IncludeCursor = options.IncludeCursor, DefaultDestination = options.Destination,
            CaptureInputPreset = new(preset.Id, preset.Name)
        };
        var selection = new CaptureSelection(target.Bounds, null, options.Destination, WindowTitle: target.Title,
            ReplaySource: new CaptureReplaySource.Windows([target], Isolated: true, IncludeOwned: false, IsSingleWindowSelection: true),
            RegionName: preset.Name)
        {
            NamingWindow = new(target.Title, application.Executable)
        };
        if (options.SelectionOnly) return new(null, selection, outputSettings: settings);

        var frame = await (takeWindow ?? InstantCapture.TakeWindowAsync)(target, settings, true, false);
        return new(frame.Image, selection with { Bounds = frame.Bounds, ReplaySource = frame.Source },
            outputSettings: settings, metadata: frame.Metadata, captureStartedAt: capturedAt);
    }
}

using SSCapture.Services;

namespace SSCapture.Capture;

internal static partial class CaptureSession
{
    internal static async Task<CaptureOutcome> SelectMonitorAsync(CaptureOptions options,
        Func<IReadOnlyList<ActiveCaptureMonitor>>? readDisplays = null,
        Func<Rectangle, AppSettings, Task<(Bitmap Image, CaptureMetadata? Metadata)>>? take = null,
        Func<CaptureStartDelay, Rectangle?, Task<CaptureDelayResult>>? wait = null)
    {
        if (options.Intent != CaptureIntent.Screenshot)
            throw new InvalidOperationException("モニター全体は静止画用です。録画には別の入力プリセットを選んでください。");
        if (options.InitialInputPreset is not { Monitor: { } monitor } preset)
            throw new InvalidOperationException("入力プリセットの「対象モニター」で撮影するモニターを登録してください。");
        preset.Validate();
        var displays = readDisplays ?? MonitorCaptureTarget.ReadDisplays;
        var target = monitor.Resolve(displays());
        var delay = options.AllowStartDelay ? preset.StartDelay : CaptureStartDelay.None;
        if (delay != CaptureStartDelay.None)
        {
            if (await (wait ?? CaptureDelay.WaitInteractivelyAsync)(delay, target.Bounds) == CaptureDelayResult.Cancelled)
                return new(null, null);
            target = MonitorCaptureTarget.ResolveOriginal(target, displays());
        }

        DateTimeOffset capturedAt = DateTimeOffset.Now;
        var destination = options.Destination;
        if (destination == OutputDestination.None && !options.SelectionOnly)
            throw new InvalidOperationException("出力先がすべてOFFです。出力プリセットを確認してください。");
        var settings = MonitorCaptureTarget.ApplyNaming((options.OutputSettings ?? preset.Apply(new AppSettings())) with
        {
            DefaultMode = CaptureMode.Monitor, FreezeFrame = false, LimitToStartingMonitor = false,
            IncludeCursor = options.IncludeCursor, DefaultDestination = destination,
            CaptureInputPreset = new(preset.Id, preset.Name)
        });
        var selection = new CaptureSelection(target.Bounds, null, destination,
            ReplaySource: new CaptureReplaySource.MonitorPreset(target), RegionName: preset.Name)
        {
            NamingWindow = target.NamingWindow
        };
        if (options.SelectionOnly) return new(null, selection, outputSettings: settings);
        var frame = await (take ?? InstantCapture.TakeWithContextAsync)(target.Bounds, settings);
        return new(frame.Image, selection, outputSettings: settings, metadata: frame.Metadata, captureStartedAt: capturedAt);
    }
}

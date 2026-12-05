using System.Globalization;
using System.Text.Json;
using SSCapture.Capture;

namespace SSCapture.Services;

internal sealed record CapturePresetReference(string Id, string Name);

internal static class CaptureSettingsSidecar
{
    internal static string Write(CaptureIntent intent, DateTimeOffset capturedAt, OutputDestination destinations,
        AppSettings settings, Rectangle? selectedBounds, Rectangle? captureBounds, Size? outputSize, WindowCrop crop,
        IReadOnlyList<Point>? polygon, CaptureReplaySource? source, string fileNamePattern, string ocrSeparator,
        bool openFolderAfterSave, string? mediaPath)
    {
        bool still = intent == CaptureIntent.Screenshot;
        if (!still && captureBounds is Rectangle videoBounds)
            outputSize = Recording.RecordingMedia.PaddedSize(videoBounds);
        var document = new
        {
            SchemaVersion = 1,
            CapturedAt = capturedAt,
            Intent = intent,
            InputPreset = settings.CaptureInputPreset ?? settings.SavedRegions.Where(preset => preset.IsDefault)
                .Select(preset => new CapturePresetReference(preset.Id, preset.Name)).FirstOrDefault(),
            OutputPreset = settings.CaptureOutputPreset ?? settings.CapturePresets.Where(preset => preset.IsDefault)
                .Select(preset => new CapturePresetReference(preset.Id, preset.Name)).FirstOrDefault(),
            Selection = new
            {
                Mode = source switch
                {
                    CaptureReplaySource.Windows when settings.DefaultMode == CaptureMode.Application => CaptureMode.Application,
                    CaptureReplaySource.Windows or CaptureReplaySource.Control or CaptureReplaySource.ControlGroup => CaptureMode.Window,
                    CaptureReplaySource.MonitorPreset => CaptureMode.Monitor,
                    CaptureReplaySource.Monitors => CaptureMode.FullScreen,
                    CaptureReplaySource.Scroll => CaptureMode.Scroll,
                    _ when polygon is not null => CaptureMode.Freeform,
                    _ => settings.DefaultMode
                },
                SelectedBounds = ToPixels(selectedBounds),
                CaptureBounds = ToPixels(captureBounds),
                OutputSize = outputSize is Size size ? new PixelSize(size.Width, size.Height) : null,
                Polygon = polygon?.Select(PixelPoint.From).ToArray(),
                MonitorBounds = source switch
                {
                    CaptureReplaySource.MonitorPreset monitor => new[] { PixelBounds.From(monitor.Target.Bounds) },
                    CaptureReplaySource.Monitors monitors => monitors.Bounds.Select(PixelBounds.From).ToArray(),
                    _ => null
                },
                IsolatedWindow = source switch
                {
                    CaptureReplaySource.Windows window => window.Isolated,
                    CaptureReplaySource.Control control => control.Isolated,
                    CaptureReplaySource.ControlGroup controls => controls.Isolated,
                    _ => (bool?)null
                },
                ClientAreaOnly = (source as CaptureReplaySource.Windows)?.ClientAreaOnly,
                IncludeOwnedWindows = (source as CaptureReplaySource.Windows)?.IncludeOwned,
                TargetMargin = source switch
                {
                    CaptureReplaySource.Windows window => window.TargetMargin,
                    CaptureReplaySource.Control control => control.TargetMargin,
                    _ => null
                },
                settings.SelectionMethod,
                settings.FixedCaptureAnchor,
                FixedSize = new PixelSize(settings.FixedWidth, settings.FixedHeight),
                AspectRatio = settings.CaptureAspectRatio,
                settings.FreezeFrame,
                settings.IncludeCursor,
                settings.LimitToStartingMonitor,
                settings.Grid20,
                settings.GridStepPixels,
                settings.SnapDistancePixels
            },
            Output = new
            {
                Destinations = destinations,
                settings.SaveDirectory,
                FileNamePattern = fileNamePattern,
                OcrSeparator = ocrSeparator,
                OpenFolderAfterSave = destinations.HasFlag(OutputDestination.File) && openFolderAfterSave,
                ClipboardContent = still && destinations.HasFlag(OutputDestination.Clipboard)
                    ? (StillClipboardContent?)settings.ClipboardContent : null,
                MetadataMode = still && destinations.HasFlag(OutputDestination.File) ? settings.MetadataMode : CaptureMetadataMode.None,
                ExternalApplicationId = destinations.HasFlag(OutputDestination.ExternalApp)
                    ? still ? settings.SelectedImageEditorId : settings.SelectedVideoEditorId : null
            },
            Screenshot = still ? new
            {
                PaddingPixels = settings.ScreenshotPaddingPixels,
                PaddingColorArgb = ScreenshotPadding.ResolveColor(settings.ScreenshotPaddingColorArgb).ToArgb(),
                ColorDepth = settings.ScreenshotColorDepth,
                WindowCrop = new { crop.Top, crop.Bottom, crop.Left, crop.Right }
            } : null,
            Recording = still ? null : new { settings.RecordSystemAudio, settings.RecordMicrophone }
        };
        string folder = Path.GetFullPath(settings.SaveDirectory);
        string stem = mediaPath is null
            ? capturedAt.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture)
            : Path.GetFileNameWithoutExtension(mediaPath);
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, document, CaptureMetadata.JsonOptions);
                stream.Flush(true);
            }
            for (int index = 0; ; index++)
            {
                string suffix = index == 0 ? "" : "_" + index.ToString("D4", CultureInfo.InvariantCulture);
                string target = Path.Combine(folder, stem + suffix + ".settings.json");
                try
                {
                    File.Move(temporary, target, false);
                    return target;
                }
                catch (IOException) when (Path.Exists(target)) { }
            }
        }
        finally { File.Delete(temporary); }
    }

    private static PixelBounds? ToPixels(Rectangle? bounds) => bounds is Rectangle value ? PixelBounds.From(value) : null;
}

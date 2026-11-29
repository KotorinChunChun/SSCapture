using System.Diagnostics;
using Microsoft.Win32;
using SSCapture.Capture;
using SSCapture.Recording;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture;

internal sealed partial class TrayApplicationContext
{
    private Form[] windowsToRestore = [];

    private void PrepareCaptureUi(bool syncClosedMenu = false)
    {
        windowsToRestore = CaptureUiPreparation.VisibleTopLevelWindows(
            Application.OpenForms.Cast<Form>().Where(f => f != namingForm && f != recordingForm));
        CaptureUiPreparation.Prepare(windowsToRestore,
            () => { feedback.HideForCapture(); menu.Close(); }, syncClosedMenu || menu.Visible);
    }

    private void RestoreCaptureSettings()
    {
        if (pendingRecording is not null || recorder is not null) return;
        Form[] previous = windowsToRestore;
        windowsToRestore = [];
        if (!exiting) CaptureUiPreparation.RestoreAll(previous);
    }

    private async Task TakeInstantAsync(int number, DisplayTarget? menuTarget = null)
    {
        if (exiting || WindowVisibility.RestorePending(namingForm))
            return;
        if (pendingRecording is not null)
        {
            WindowVisibility.RestorePending(recordingForm);
            return;
        }

        if (busy)
            return;
        busy = true;
        RefreshMenu();
        try
        {
            PrepareCaptureUi(syncClosedMenu: menuTarget is not null);
            DateTimeOffset capturedAt = DateTimeOffset.Now;
            var displays = MonitorCaptureTarget.ReadDisplays();
            var monitor = menuTarget is null ? new MonitorCaptureTarget(number).Resolve(displays)
                : displays.SingleOrDefault(display => StringComparer.OrdinalIgnoreCase.Equals(display.DeviceName, menuTarget.DeviceName))
                    ?? throw new InvalidOperationException("選択したモニターの接続を確認できませんでした。");
            Rectangle bounds = monitor.Bounds;
            var captureSettings = MonitorCaptureTarget.ApplyNaming(settings);
            var capture = await InstantCapture.TakeWithContextAsync(bounds, captureSettings);
            using Bitmap image = capture.Image;
            // Keep capture exclusive until output completes. The optional protected
            // completion toast is shown only after pixels have been acquired.
            StoreStatus(await InstantCapture.DeliverAsync(image, captureSettings, capturedAt, output, regionName: $"画面{number}",
                captureBounds: bounds, metadata: capture.Metadata,
                replaySource: new CaptureReplaySource.MonitorPreset(monitor), namingWindow: monitor.NamingWindow));
        }
        catch (Exception ex)
        {
            StoreStatus("即時撮影できませんでした: " + ex.Message, true);
        }
        finally
        {
            busy = false;
            RestoreCaptureSettings();
            if (!exiting)
            {
                RefreshMenu();
                FlushFeedback();
            }
        }
    }

    private static CaptureOptions CreateCaptureOptions(CaptureMode mode, CaptureIntent intent, AppSettings startSettings,
        SavedRegion? inputPreset, CapturePreset? outputPreset) =>
        new(mode, intent, startSettings.DefaultDestination, startSettings.FreezeFrame,
            IncludeRecordingImage: intent == CaptureIntent.Recording && RecordingNeedsOcrImage(startSettings),
            IncludeCursor: startSettings.IncludeCursor, FixedSize: new Size(startSettings.FixedWidth, startSettings.FixedHeight),
            FixedAnchor: startSettings.FixedCaptureAnchor, LimitToStartingMonitor: startSettings.LimitToStartingMonitor,
            Grid20: startSettings.Grid20, ShowSelectionGuide: startSettings.ShowSelectionGuide, OutputSettings: startSettings,
            DimCaptureBackground: startSettings.DimCaptureBackground, InitialInputPreset: inputPreset, InitialOutputPreset: outputPreset)
        { EnableStartDelay = true };

    // 既定または登録済みの出力プリセットのどれかがOCR命名でファイル保存する場合、録画開始時の画像を残す。
    private static bool RecordingNeedsOcrImage(AppSettings startSettings) =>
        FileNamePattern.RequiresOcrNaming(startSettings.DefaultDestination, startSettings.FileNamePattern)
        || startSettings.CapturePresets.Any(p => FileNamePattern.RequiresOcrNaming(p.Destination, p.FileNamePattern));

    private async Task TakeCaptureAsync(CaptureMode mode, CaptureIntent intent, SavedRegion? inputPreset = null, bool showPreviousOnEscape = false, ResolvedPresetCapture? presetCapture = null)
    {
        if (busy || exiting || pendingRecording is not null)
            return;
        if (intent == CaptureIntent.Recording &&
            !CheckRecordingTools())
            return;
        busy = true;
        RefreshMenu();
        CaptureSettingsLink? settingsLink = null;
        bool showPrevious = false;
        DateTimeOffset capturedAt = DateTimeOffset.Now;
        try
        {
            PrepareCaptureUi();
            AppSettings startSettings = presetCapture?.Settings ?? (inputPreset is null
                ? settings : ResolvedPresetCapture.Resolve(settings, inputPreset.Id, null).Settings);
            using CaptureOutcome outcome = await CaptureSession.SelectAsync(
                CreateCaptureOptions(mode, intent, startSettings, inputPreset ?? settings.SavedRegions.FirstOrDefault(p => p.IsDefault), presetCapture?.Output),
                SaveGrid20, SaveGuideVisibility);
            capturedAt = outcome.CaptureStartedAt ?? capturedAt;
            if (outcome.OpenSettings)
                settingsLink = outcome.SettingsLink ?? new(CaptureSettingsDestination.General);
            if (outcome.Selection is null)
            {
                showPrevious = showPreviousOnEscape && outcome.EscapedBeforeSelectionInput;
                StoreStatus("選択をキャンセルしました。");
                return;
            }

            if (outcome.Selection.Destination == OutputDestination.None)
            {
                Report("出力先がすべてOFFです。", false);
                return;
            }

            string? fileName = null;
            AppSettings captureSettings = outcome.OutputSettings ?? settings;
            string regionName = outcome.Selection.RegionName ?? "撮影";
            FileNamePlan? namePlan = new(captureSettings.FileNamePattern, capturedAt, intent,
                intent == CaptureIntent.Recording && FileNamePattern.UsesOcr(captureSettings.FileNamePattern) ? "OCRなし" : "",
                Region: regionName, Window: outcome.Selection.NamingWindow);
            if (intent == CaptureIntent.Recording && FileNamePattern.RequiresOcrNaming(outcome.Selection.Destination, captureSettings.FileNamePattern))
            {
                using var naming = new OcrNameForm(outcome.Image ?? throw new InvalidOperationException("OCR用画像がありません。"),
                    captureSettings, intent, capturedAt, regionName: regionName, namingWindow: outcome.Selection.NamingWindow);
                namingForm = naming;
                DialogResult result;
                try
                {
                    result = naming.ShowDialog();
                }
                finally
                {
                    namingForm = null;
                }

                if (result != DialogResult.OK)
                {
                    StoreStatus("OCR命名をキャンセルしました。");
                    return;
                }

                fileName = naming.FileName;
                namePlan = naming.NamePlan;
                captureSettings = naming.OutputSettings;
            }

            if (intent == CaptureIntent.Recording)
            {
                recordingFileName = fileName;
                recordingNamePlan = namePlan;
                PrepareRecording(outcome.Selection, captureSettings);
            }
            else if (outcome.Image is not null)
            {
                var namingFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Func<Bitmap, Task<ScreenshotFileName?>>? requestFileName = FileNamePattern.RequiresOcrNaming(outcome.Selection.Destination, captureSettings.FileNamePattern) ? async namingImage =>
                {
                    try
                    {
                        return await RequestScreenshotFileNameAsync(namingImage, captureSettings, capturedAt, regionName, outcome.Selection.NamingWindow);
                    }
                    finally
                    {
                        namingFinished.TrySetResult();
                    }
                }
                : null;
                var selection = outcome.Selection;
                var delivery = output.ScreenshotAsync(outcome.Image, selection.Destination, captureSettings, fileName, namePlan, capturedAt,
                    captureBounds: selection.Bounds, requestFileNameForImage: requestFileName, metadata: outcome.Metadata,
                    capturePolygon: selection.Polygon, windowTitle: selection.WindowTitle, replaySource: selection.ReplaySource);
                Report(await AwaitDeliveryAsync(delivery, requestFileName is null ? null : namingFinished.Task), false);
            }
        }
        catch (Exception ex)
        {
            Report("撮影できませんでした: " + ex.Message, true);
        }
        finally
        {
            busy = false;
            RestoreCaptureSettings();
            if (!exiting)
            {
                RefreshMenu();
                FlushFeedback();
                if (showPrevious) feedback.ShowPreviousScreenshot(settings);
                if (settingsLink is not null)
                    ShowSettings(settingsLink);
            }
        }
    }

    private Task<ScreenshotFileName?> RequestScreenshotFileNameAsync(Bitmap image, AppSettings captureSettings, DateTimeOffset capturedAt, string regionName, CaptureWindowName? namingWindow)
    {
        using var naming = new OcrNameForm(image, captureSettings, CaptureIntent.Screenshot, capturedAt, regionName: regionName, namingWindow: namingWindow);
        namingForm = naming;
        try
        {
            if (naming.ShowDialog() != DialogResult.OK) return Task.FromResult<ScreenshotFileName?>(null);
            var confirmed = naming.OutputSettings;
            return Task.FromResult<ScreenshotFileName?>(new(naming.FileName, naming.NamePlan, confirmed.OpenFolderAfterSave, confirmed.OcrSeparator));
        }
        finally
        {
            namingForm = null;
        }
    }
}

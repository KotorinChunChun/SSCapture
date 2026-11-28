using SSCapture.Services;

namespace SSCapture.Capture;

internal sealed partial class SessionController
{
    private nint focusBeforeSelection;
    private bool selectingControl, controlPress, confirmingControl, controlHoldCancelled;
    private bool previewControl;
    private CaptureControlDrag? controlDrag;
    private Point controlDragStart;
    private Size controlDragThreshold;
    private CaptureControlTarget? startingControl;
    private Task? controlDragLookup;
    private Dictionary<CaptureWindow, WindowCapturePreview>? controlDragPreviews;
    private int previewedControlCount;
    internal IReadOnlyList<WindowCaptureFrame> ControlDragFrames { get; private set; } = [];
    internal bool HasControlDrag => controlDrag is not null;
    internal int SelectedControlCount => controlDrag?.Selected.Count ?? 0;
    private Task? controlLookup;
    private string? controlConfirmationError;
    private int controlVersion, controlActivation;
    private (Point Point, CaptureWindow? Window)? controlRequest;
    private (CaptureWindow Window, Rectangle Bounds, ControlIdentity? Identity)? controlCandidate;
    internal Rectangle ControlBounds => MarginSelection ?? controlCandidate?.Bounds ?? Rectangle.Empty;
    internal bool SelectingControl => selectingControl;
    internal bool UsesControlPreview => selectingControl && previewControl && !HasControlDrag;
    private bool ControlPreviewReady => windowPreviewIsControl && controlCandidate is { } candidate
        && windowPreview?.Target == candidate.Window && PreviewFrame is { } frame && frame.Bounds.Contains(candidate.Bounds);

    private void UpdateControlSelection(bool enabled, Point pointer, bool preview)
    {
        if (!enabled)
        {
            if (suppressedButtons == MouseButtons.None) controlHoldCancelled = false;
            ExitControlSelection();
            return;
        }
        if (controlHoldCancelled) return;
        if (!selectingControl)
        {
            selectingControl = true;
            previewControl = preview;
            controlConfirmationError = null;
            if (focusBeforeSelection != 0 && CaptureNative.OwnsForegroundWindow()
                && CaptureNative.SetForegroundWindow(focusBeforeSelection))
            {
                foreach (CaptureOverlay overlay in overlays)
                    if (overlay.Visible) overlay.RaiseWithoutActivation();
                if (guide?.Visible == true) CaptureNative.RaiseWithoutActivation(guide.Handle);
                if (dragOwner is not null && !dragOwner.Capture) dragOwner.Capture = true;
            }
        }
        if (HasControlDrag) return;
        CaptureWindow? window = findWindow?.Invoke(pointer);
        if (UsesControlPreview && controlCandidate is { } selected && selected.Bounds.Contains(pointer)
            && window?.Handle != selected.Window.Handle)
            return; // The preview stays selectable over the window that originally covered it.
        if (FrozenScreenshot && window is not null && FrozenCaptureTargets.IsBrowser(window) && !Snapshot.FrozenControlsReady.IsCompleted)
        {
            controlRequest = null;
            if (controlCandidate is not null)
            {
                controlCandidate = null;
                RefreshOverlays();
            }
            return;
        }
        if (controlRequest is { } previous && previous.Point == pointer && previous.Window == window) return;
        controlRequest = (pointer, window);
        if (FrozenScreenshot) controlConfirmationError = null;
        controlVersion++;
        if (controlCandidate is { } candidate && (candidate.Window.Handle != window?.Handle || !candidate.Bounds.Contains(pointer)))
        {
            controlCandidate = null;
            RefreshOverlays();
        }
        if (FrozenScreenshot)
        {
            var entry = window is not null ? Snapshot.FrozenTargets?.HitControl(window, pointer, SelectionMonitors) : null;
            controlCandidate = window is not null && entry is not null ? (window, ToRectangle(entry.Hit.Bounds), entry.Hit.Identity) : null;
            RefreshOverlays();
            return;
        }
        if (controlLookup is not { IsCompleted: false } && window is not null) controlLookup = LookupControlsAsync();
    }

    private static Rectangle ToRectangle(PixelBounds bounds) => new(bounds.X, bounds.Y, bounds.Width, bounds.Height);

    private async Task LookupControlsAsync()
    {
        while (!FrozenScreenshot && selectingControl && controlRequest is { Window: { } window, Point: var point })
        {
            int version = controlVersion;
            int activation = controlActivation;
            ControlHit? hit = null;
            CaptureWindow observedWindow = window;
            try
            {
                Rectangle actual = CaptureNative.RequireCaptureWindow(window);
                observedWindow = window with { Bounds = actual };
                hit = await CaptureContextClient.Shared.FindControlAsync(new(window.Handle.ToInt64(), window.ProcessId,
                    PixelBounds.From(actual), PixelPoint.From(point)));
            }
            catch (InvalidOperationException) { }
            if (completed || FrozenScreenshot || !selectingControl) break;
            if (activation != controlActivation || controlRequest is not { } latest
                || latest.Window != window || version != controlVersion && hit is null) continue;
            Rectangle found = hit is { Bounds: var pixels } ? ToRectangle(pixels) : Rectangle.Empty;
            if (version != controlVersion && !found.Contains(latest.Point)) continue;
            controlCandidate = !found.IsEmpty && CaptureGeometry.IsFullyCovered(found, SelectionMonitors)
                ? (observedWindow, found, hit!.Identity) : null;
            RefreshOverlays();
            break;
        }
    }

    private void ExitControlSelection(bool restoreOverlayFocus = true)
    {
        if (!selectingControl) return;
        selectingControl = false;
        controlConfirmationError = null;
        confirmingControl = false;
        controlActivation++;
        controlVersion++;
        controlRequest = null;
        controlCandidate = null;
        controlDrag = null;
        ClearControlDragPreviews();
        startingControl = null;
        controlDragLookup = null;
        if (controlPress)
        {
            suppressedButtons |= pressedButton;
            ReleasePointer();
        }
        controlPress = false;
        if (restoreOverlayFocus && CaptureNative.GetForegroundWindow() == focusBeforeSelection)
        {
            var overlay = dragOwner ?? overlays.FirstOrDefault(value => value.Visible && value.MonitorBounds.Contains(Pointer));
            overlay?.Activate();
            overlay?.Focus();
        }
        if (!completed) RefreshOverlays();
    }

    private void BeginControlPress(CaptureOverlay overlay)
    {
        controlPress = true;
        controlDragStart = Pointer;
        controlDragThreshold = CaptureNative.DragThreshold(overlay.DeviceDpi);
        startingControl = UsesControlPreview && controlCandidate is { } target && target.Bounds.Contains(Pointer)
            && findWindow?.Invoke(Pointer)?.Handle != target.Window.Handle
            ? new(target.Window, target.Bounds, target.Identity) : null;
        overlay.Capture = true;
    }

    private void MoveControlDrag(Point pointer)
    {
        if (!controlPress) return;
        if (controlDrag is null)
        {
            if (!SelectionGesture.ExceedsThreshold(controlDragStart, pointer, controlDragThreshold)) return;
            controlDrag = new(controlDragStart);
            controlRequest = null;
            ResetTargetMargin();
        }
        controlDrag.Move(pointer, findWindow, startingControl);
        UpdateControlDragPreviews(controlDrag);
        startingControl = null;
        if (FrozenScreenshot)
        {
            ResolveFrozenControlDrag(controlDrag);
        }
        else if (controlDragLookup is not { IsCompleted: false } && controlDrag.NextWindow is not null)
            controlDragLookup = ResolveControlDragAsync(controlDrag);
    }

    private void ResolveFrozenControlDrag(CaptureControlDrag drag)
    {
        while (drag.NextWindow is { } window && (!FrozenCaptureTargets.IsBrowser(window) || Snapshot.FrozenControlsReady.IsCompleted))
            drag.SetLayout(window, window, Snapshot.FrozenTargets?.ControlLayout(window, SelectionMonitors), SelectionMonitors);
    }

    private async Task ResolveControlDragAsync(CaptureControlDrag drag)
    {
        if (controlLookup is { } hover) await hover;
        while (!completed && !FrozenScreenshot && ReferenceEquals(controlDrag, drag) && drag.NextWindow is { } window)
        {
            CaptureWindow observed = window;
            ControlLayout? layout = null;
            try
            {
                Rectangle actual = CaptureNative.RequireCaptureWindow(window);
                observed = window with { Bounds = actual };
                layout = await CaptureContextClient.Shared.FindControlLayoutAsync(new(window.Handle.ToInt64(), window.ProcessId,
                    PixelBounds.From(actual), null));
            }
            catch (InvalidOperationException) { }
            if (completed || FrozenScreenshot || !ReferenceEquals(controlDrag, drag)) return;
            drag.SetLayout(window, observed, layout, SelectionMonitors);
            UpdateControlDragPreviews(drag);
            RefreshOverlays();
        }
    }

    private async void ConfirmControlDrag(CaptureControlDrag drag)
    {
        controlPress = false;
        ReleasePointer();
        confirmingControl = true;
        controlConfirmationError = null;
        try
        {
            RefreshOverlays();
            if (FrozenScreenshot)
            {
                ResolveFrozenControlDrag(drag);
                if (drag.NextWindow is not null) await Snapshot.FrozenControlsReady;
            }
            else if (controlDragLookup is { } pending) await pending;
            if (completed || !ReferenceEquals(controlDrag, drag)) return;
            if (FrozenScreenshot) ResolveFrozenControlDrag(drag);
            if (drag.LayoutUnavailable)
                throw new InvalidOperationException(FrozenScreenshot ? FrozenCaptureTargets.ControlUnavailable
                    : "ドラッグ経路のコントロール情報を取得できませんでした。選び直してください。");
            var targets = drag.Selected.ToArray();
            if (targets.Length == 0) throw new InvalidOperationException("撮影できるコントロールが見つかりません。");
            if (!FrozenScreenshot)
                foreach (var window in targets.Select(target => target.Window).DistinctBy(window => window.Handle))
                    if (CaptureNative.RequireCaptureWindow(window) != window.Bounds)
                        throw new InvalidOperationException("対象の位置が変わりました。もう一度選び直してください。");

            var regions = targets.Select(target => target.Bounds).Distinct().ToArray();
            var group = new CaptureReplaySource.ControlGroup(targets, previewControl || UsesWindowSource);
            CompleteSelection(new(drag.SelectionBounds, null, Destination,
                WindowTitle: $"コントロール {targets.Length} 件", Composite: new(Regions: regions), ReplaySource: group));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
            if (!completed && ReferenceEquals(controlDrag, drag))
            {
                controlConfirmationError = ex.Message;
                if (FrozenScreenshot) frozenSelectionError = ex.Message;
            }
        }
        finally
        {
            if (!completed && ReferenceEquals(controlDrag, drag))
            {
                confirmingControl = false;
                controlDrag = null;
                ClearControlDragPreviews();
                controlDragLookup = null;
                controlCandidate = null;
                controlRequest = null;
                RefreshOverlays();
            }
        }
    }

    private void UpdateControlDragPreviews(CaptureControlDrag drag)
    {
        if (FrozenScreenshot || (!previewControl && !UsesWindowSource) || previewedControlCount == drag.Selected.Count) return;
        previewedControlCount = drag.Selected.Count;
        var previews = controlDragPreviews ??= [];
        foreach (var target in drag.Selected)
        {
            var window = target.Window;
            if (previews.ContainsKey(window)) continue;
            var preview = new WindowCapturePreview(window, OutputSettings.IncludeCursor, [window], useSelectionCursor: true,
                selectionCursor: OutputSettings.IncludeCursor ? Snapshot.StartCursor?.Copy() : null);
            previews.Add(window, preview);
            _ = ShowControlDragFrameAsync(previews, preview);
        }
    }

    private async Task ShowControlDragFrameAsync(Dictionary<CaptureWindow, WindowCapturePreview> previews, WindowCapturePreview pending)
    {
        try { await pending.Frame; }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException) { return; }
        if (completed || !ReferenceEquals(controlDragPreviews, previews)) return;
        ControlDragFrames = previews.Values.OrderByDescending(item => item.Target.ZOrder)
            .Select(item => item.Frame).Where(frame => frame.IsCompletedSuccessfully).Select(frame => frame.Result).ToArray();
        RefreshOverlays();
    }

    private Dictionary<CaptureWindow, WindowCapturePreview>? DetachControlDragPreviews()
    {
        var previews = controlDragPreviews;
        controlDragPreviews = null;
        previewedControlCount = 0;
        ControlDragFrames = [];
        return previews;
    }

    private void ClearControlDragPreviews()
    {
        if (DetachControlDragPreviews() is { } previews)
            foreach (var preview in previews.Values) preview.Dispose();
    }

    private async void ConfirmControl(Point pointer)
    {
        controlPress = false;
        ReleasePointer();
        confirmingControl = true;
        controlConfirmationError = null;
        int activation = controlActivation;
        try
        {
            RefreshOverlays();
            if (FrozenScreenshot && findWindow?.Invoke(pointer) is { } window && FrozenCaptureTargets.IsBrowser(window))
            {
                await Snapshot.FrozenControlsReady;
                if (StillConfirming()) UpdateControlSelection(true, pointer, previewControl);
            }
            else if (!FrozenScreenshot && controlLookup is { } lookup) await lookup;
            if (!StillConfirming()) return;
            if (controlCandidate is not { } control || !control.Bounds.Contains(pointer))
                throw new InvalidOperationException(FrozenScreenshot ? FrozenCaptureTargets.ControlUnavailable
                    : "撮影できるコントロールが見つかりません。");
            bool isolated = UsesControlPreview || UsesWindowSource;
            if (isolated)
            {
                if (windowPreview is { } preview) await preview.Frame;
                if (!StillConfirming()) return;
                if (!ControlPreviewReady) throw new InvalidOperationException("コントロールのプレビューを取得できません。");
            }
            if (!FrozenScreenshot)
            {
                Rectangle current = CaptureNative.RequireCaptureWindow(control.Window);
                if (current != control.Window.Bounds || !current.Contains(control.Bounds))
                    throw new InvalidOperationException("対象の位置が変わりました。もう一度選び直してください。");
            }
            UpdateTargetMargin();
            var source = new CaptureReplaySource.Control(control.Window, control.Identity, isolated) { TargetMargin = AppliedTargetMargin };
            CompleteSelection(new(ControlBounds, null, Destination, ControlSource: source));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
            if (StillConfirming())
            {
                controlConfirmationError = ex.Message;
                if (FrozenScreenshot) frozenSelectionError = ex.Message;
            }
        }
        finally
        {
            if (StillConfirming())
            {
                confirmingControl = false;
                if (controlConfirmationError is not null)
                {
                    controlCandidate = null;
                    controlRequest = null;
                    waitingForSecondPoint = false;
                    gesture.Reset();
                }
                RefreshOverlays();
            }
        }

        bool StillConfirming() => !completed && confirmingControl && controlActivation == activation;
    }
}

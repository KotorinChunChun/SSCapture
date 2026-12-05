namespace SSCapture.Capture;

internal sealed partial class SessionController
{
    private bool waitingForSecondPoint;
    private Point? precisePointer;
    private RectangleReview? review;
    private Rectangle ReviewLimit => selectionBounds ?? Snapshot.Bounds;
    internal bool ReviewingRectangle => review is not null;
    internal bool TwoPointSelection => IsRectangleMode && OutputSettings.SelectionMethod != CaptureSelectionMethod.Drag;

    internal void ChangeSelectionMethod(CaptureSelectionMethod method)
    {
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        if (completed || OutputSettings.SelectionMethod == method) return;
        AbortSelection();
        OutputSettings = OutputSettings with { SelectionMethod = method };
        UpdateMenu();
        ReplaceGuide();
        RefreshOverlays();
    }

    internal void ChangeMagnifierVisibility(bool enabled)
    {
        if (completed || OutputSettings.ShowMagnifier == enabled) return;
        OutputSettings = OutputSettings with { ShowMagnifier = enabled };
        UpdateMenu();
        RefreshOverlays();
    }

    internal void ChangeSharePresentation(bool enabled)
    {
        if (completed || OutputSettings.ShareCapturePresentation == enabled) return;
        OutputSettings = OutputSettings with { ShareCapturePresentation = enabled };
        guide?.SetShared(enabled);
        UpdateMenu();
        RefreshOverlays();
    }

    private void OnTwoPointClick()
    {
        ReleasePointer();
        if (!waitingForSecondPoint)
        {
            waitingForSecondPoint = true;
            gesture.Begin(Pointer, new Size(2, 2), lastSnap && precisePointer is null);
            RefreshOverlays();
            return;
        }
        if (gesture.ConfirmTwoPoint(Destination) is CaptureSelection selection)
        {
            if (OutputSettings.SelectionMethod == CaptureSelectionMethod.TwoClicksAdjust)
            {
                review = new(selection.Bounds, Pointer);
                waitingForSecondPoint = false;
                gesture.Reset();
                RefreshOverlays();
            }
            else CompleteSelection(selection);
        }
        else RefreshOverlays();
    }

    private void PressReview(CaptureOverlay overlay, MouseButtons button, Point point)
    {
        if (HasPointerPress || review is not { } frame) return;
        var action = OutputSettings.CaptureMouse.During(button);
        if (action == CaptureClickAction.Cancel) { AbortSelection(); return; }
        if (action == CaptureClickAction.ToggleMagnifier) { ChangeMagnifierVisibility(!OutputSettings.ShowMagnifier); return; }
        if (OutputSettings.CaptureMouse.Before(button) != CaptureClickAction.Select || !frame.Begin(point)) return;
        dragOwner = overlay;
        pressedButton = button;
        overlay.Capture = true;
        if (!overlay.Capture) AbortSelection();
        else RefreshOverlays();
    }

    private bool ReviewKey(Keys keyData)
    {
        if (review is not { } frame) return false;
        if ((keyData & Keys.KeyCode) == Keys.Enter && !frame.Editing)
        {
            CompleteSelection(new(frame.Bounds, null, Destination));
            return true;
        }
        if (frame.Editing) return false;
        Size offset = ArrowOffset(keyData, (keyData & Keys.Shift) != 0 ? 10 : 1);
        if (offset.IsEmpty) return false;
        frame.Nudge(offset, ReviewLimit);
        RefreshOverlays();
        return true;
    }

    private bool NudgeCursor(Keys keys)
    {
        int step = Mode == CaptureMode.FixedRegion && (keys & Keys.Shift) != 0 ? 10 : 1;
        Size delta = ArrowOffset(keys, step);
        if (delta.IsEmpty || Mode == CaptureMode.FixedRegion && gesture.FixedPosition is not null) return false;
        if (!captureWindowsKey && Mode == CaptureMode.FixedRegion)
        {
            if (!gesture.Nudge(keys)) return false;
        }
        else
        {
            Point target = Pointer + delta;
            Point? actual = captureWindowsKey ? MovePointerToCorner(target) : target;
            if (actual is Point point)
            {
                precisePointer = point;
                ApplyPointerInput(point, activeModifiers, forceMove: true);
            }
        }
        hasSelectionInput = true;
        RefreshOverlays();
        return true;
    }

    private static Size ArrowOffset(Keys keys, int step) => (keys & Keys.KeyCode) switch
    {
        Keys.Left => new(-step, 0),
        Keys.Right => new(step, 0),
        Keys.Up => new(0, -step),
        Keys.Down => new(0, step),
        _ => Size.Empty
    };
}

using SSCapture.Capture;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class ScrollCaptureForm : BrandedForm
{
    private readonly TaskCompletionSource<Bitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 180 };
    private readonly Label status = new() { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly PictureBox preview = new() { Name = "ScrollCapturePreview", Dock = DockStyle.Fill,
        SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(224, 229, 234) };
    private readonly Button undo = SettingsForm.MakeButton("直前の追加を戻す", "UndoScrollCapture");
    private readonly Button confirm = SettingsForm.MakeButton("撮影を確定", "ConfirmScrollCapture", ButtonRole.Primary);
    private readonly Rectangle viewport;
    private readonly ScrollFrameStitcher stitcher;
    private readonly Func<Bitmap> takeFrame;
    private readonly IReadOnlyList<Rectangle> monitors;
    private CaptureWindowsKey? escape;
    private bool pending, stopped, limitReached, confirming, undoing;

    internal ScrollCaptureForm(Rectangle viewport, ScrollFrameStitcher stitcher, Func<Bitmap> takeFrame,
        IReadOnlyList<Rectangle> monitors) : base("スクロール撮影")
    {
        this.viewport = viewport;
        this.stitcher = stitcher;
        this.takeFrame = takeFrame;
        this.monitors = monitors;

        Name = "ScrollCaptureForm";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(490, 342);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), RowCount = 3, ColumnCount = 1 };
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        body.Controls.Add(preview, 0, 0);
        status.Name = "ScrollCaptureStatus";
        body.Controls.Add(status, 0, 1);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var cancel = SettingsForm.MakeButton("取り消す", "CancelScrollCapture");
        cancel.Click += (_, _) => Close();
        confirm.Click += (_, _) => Confirm();
        undo.Click += async (_, _) => await UndoAsync();
        undo.Width = 144;
        buttons.Controls.AddRange([confirm, cancel, undo]);
        body.Controls.Add(buttons, 0, 2);
        Controls.Add(body);
        AcceptButton = confirm;
        CancelButton = cancel;
        UpdateHeight();
        UpdateButtons();
        timer.Tick += (_, _) => _ = SampleAsync();
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Location = FindPanelLocation(ViewportWorkAreas(), viewport, Size);
        timer.Start();
        bool protectedWindow = CaptureNative.SetWindowDisplayAffinity(Handle, CaptureNative.ExcludeFromCapture);
        if (!protectedWindow && Bounds.IntersectsWith(viewport))
        {
            StopCollecting("操作窓が対象と重なっています。");
        }
    }

    private static IEnumerable<Rectangle> ViewportWorkAreas() =>
        Screen.AllScreens.Select(screen => screen.WorkingArea);

    internal static Point FindPanelLocation(IEnumerable<Rectangle> workAreas, Rectangle viewport, Size panelSize)
    {
        Rectangle[] ordered = workAreas.OrderByDescending(area => area.IntersectsWith(viewport)).ToArray();
        foreach (Rectangle area in ordered)
        {
            var locations = new[]
            {
                new Point(area.Right - panelSize.Width, area.Bottom - panelSize.Height),
                new Point(area.Left, area.Bottom - panelSize.Height),
                new Point(area.Left, area.Top),
                new Point(area.Right - panelSize.Width, area.Top),
                new Point(area.Left, viewport.Bottom),
                new Point(area.Left, viewport.Top - panelSize.Height),
                new Point(viewport.Right, area.Top),
                new Point(viewport.Left - panelSize.Width, area.Top)
            };
            foreach (Point location in locations)
            {
                var proposed = new Rectangle(location, panelSize);
                if (area.Contains(proposed) && !proposed.IntersectsWith(viewport)) return location;
            }
        }
        return ordered.FirstOrDefault().Location;
    }

    internal Task<Bitmap?> Completion => completion.Task;

    internal void Start(bool interceptEscape)
    {
        if (interceptEscape)
            escape = new CaptureWindowsKey(() => true, () => CaptureNative.OwnsForegroundWindow()
                || CaptureNative.TryCursorPosition(out Point point) && viewport.Contains(point), interceptWindowsKey: false);
        Location = FindPanelLocation(ViewportWorkAreas(), viewport, Size);
        Show();
    }

    private async Task SampleAsync()
    {
        if (escape?.TakeEscape() == true) { Close(); return; }
        if (pending || stopped || undoing || !timer.Enabled) return;
        pending = true;
        try
        {
            ScrollFrameResult result = await Task.Run(() =>
            {
                if (!CaptureNative.MonitorBounds().SequenceEqual(monitors))
                    throw new InvalidOperationException("ディスプレイの配置が変わりました。");
                using Bitmap frame = takeFrame();
                return stitcher.Add(frame);
            });
            if (IsDisposed) return;
            if (result == ScrollFrameResult.Limit)
            {
                limitReached = true;
                StopCollecting("画像上限に達しました。");
            }
            else if (result == ScrollFrameResult.Unmatched)
                UpdateHeight("重なりを判定できません。少し戻し、ゆっくり下へスクロールしてください。");
            else if (result == ScrollFrameResult.Returning)
                UpdateHeight("直前の追加を戻しました。最後に合成した位置までスクロールを戻してください。");
            else
            {
                if (result is ScrollFrameResult.First or ScrollFrameResult.Appended) UpdatePreview();
                UpdateHeight();
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed) StopCollecting(ex.Message);
        }
        finally
        {
            pending = false;
            if (!IsDisposed) UpdateButtons();
        }
    }

    private async Task UndoAsync()
    {
        if (undoing || confirming) return;
        undoing = true;
        UpdateButtons();
        try
        {
            while (pending && !IsDisposed) await Task.Delay(20);
            if (IsDisposed || !stitcher.UndoLast()) return;
            if (limitReached) { limitReached = false; stopped = false; }
            UpdatePreview();
            UpdateHeight(stopped ? "直前の追加を戻しました。"
                : "直前の追加を戻しました。最後に合成した位置までスクロールを戻してください。");
        }
        catch (Exception ex)
        {
            if (!IsDisposed) StopCollecting(ex.Message);
        }
        finally
        {
            undoing = false;
            if (!IsDisposed) UpdateButtons();
        }
    }

    private void UpdatePreview()
    {
        var previous = preview.Image;
        preview.Image = stitcher.BuildPreview(new Size(448, 250));
        previous?.Dispose();
    }

    private void UpdateButtons()
    {
        undo.Enabled = !undoing && !confirming && stitcher.CanUndo;
        confirm.Enabled = !undoing && !confirming && stitcher.Height > 0;
    }

    private void StopCollecting(string reason)
    {
        stopped = true;
        UpdateHeight(reason);
        // Keep the timer running for Escape after reaching the image limit.
    }

    private void UpdateHeight(string? message = null)
    {
        string size = $"{viewport.Width}×{stitcher.Height} px";
        string text = message is null ? size : $"{size}{Environment.NewLine}{message}";
        if (status.Text == text) return;
        status.Text = text;
        status.AccessibleDescription = text;
    }

    private async void Confirm()
    {
        if (confirming || undoing) return;
        confirming = true;
        UpdateButtons();
        timer.Stop();
        // A sampling task owns the assembler until it returns to the UI thread.
        while (pending && !IsDisposed) await Task.Delay(20);
        if (IsDisposed) return;
        try
        {
            completion.TrySetResult(stitcher.Build());
        }
        catch (Exception ex) { completion.TrySetException(ex); }
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            preview.Image?.Dispose();
            escape?.Dispose();
            completion.TrySetResult(null);
        }
        base.Dispose(disposing);
    }
}

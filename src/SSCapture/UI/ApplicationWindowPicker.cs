using SSCapture.Capture;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class ApplicationWindowPicker : BrandedForm
{
    private readonly ListBox windows;

    private ApplicationWindowPicker(IReadOnlyList<ApplicationCaptureWindow> candidates) : base("撮影するウィンドウを選択")
    {
        Name = "ApplicationWindowPicker";
        ClientSize = new Size(600, 300);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = MaximizeBox = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), RowCount = 2, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        windows = new ListBox { Name = "ApplicationCaptureWindows", Dock = DockStyle.Fill, IntegralHeight = false,
            HorizontalScrollbar = true, FormattingEnabled = true };
        windows.Format += (_, e) =>
        {
            if (e.ListItem is not CaptureWindow window) return;
            e.Value = $"{window.Title}  ({window.Bounds.X}, {window.Bounds.Y}) {window.Bounds.Width}×{window.Bounds.Height}";
        };
        windows.Items.AddRange(candidates.Select(candidate => (object)candidate.Window).ToArray());
        layout.Controls.Add(windows, 0, 0);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = SettingsForm.MakeButton("キャンセル", "CancelApplicationCapture");
        cancel.DialogResult = DialogResult.Cancel;
        var capture = SettingsForm.MakeButton("選択", "ConfirmApplicationCapture");
        capture.Enabled = false;
        capture.DialogResult = DialogResult.OK;
        windows.SelectedIndexChanged += (_, _) => capture.Enabled = windows.SelectedItem is CaptureWindow;
        windows.DoubleClick += (_, _) => { if (capture.Enabled) capture.PerformClick(); };
        actions.Controls.AddRange([cancel, capture]);
        layout.Controls.Add(actions, 0, 1);
        AcceptButton = capture;
        CancelButton = cancel;
        ActiveControl = windows;
    }

    internal static CaptureWindow? Pick(IReadOnlyList<ApplicationCaptureWindow> candidates)
    {
        using var picker = new ApplicationWindowPicker(candidates);
        return picker.ShowDialog() == DialogResult.OK ? picker.windows.SelectedItem as CaptureWindow : null;
    }
}

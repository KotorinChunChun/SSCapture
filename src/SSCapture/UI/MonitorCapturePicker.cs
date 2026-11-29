using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class MonitorCapturePicker : BrandedForm
{
    private readonly ListBox monitors;

    internal MonitorCapturePicker(IReadOnlyList<ActiveCaptureMonitor> displays, bool useHardware, Action<string>? copyId = null)
        : base(useHardware ? "HWIDでモニターを選択" : "番号でモニターを選択")
    {
        Name = "MonitorCapturePicker";
        ClientSize = new Size(820, 350);
        MinimumSize = new Size(720, 320);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        copyId ??= Clipboard.SetText;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), RowCount = 5, ColumnCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        monitors = new ListBox { Name = "CaptureMonitorCandidates", Dock = DockStyle.Fill, IntegralHeight = false,
            HorizontalScrollbar = true, FormattingEnabled = true };
        monitors.Format += (_, e) =>
        {
            if (e.ListItem is ActiveCaptureMonitor monitor)
                e.Value = monitor.Summary + " · HWID " + (monitor.HardwareId ?? "取得不可");
        };
        monitors.Items.AddRange(displays.Cast<object>().ToArray());
        layout.Controls.Add(monitors, 0, 0);
        layout.SetColumnSpan(monitors, 3);
        var status = new Label { Name = "MonitorPickerStatus", AutoEllipsis = true, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft };
        layout.Controls.Add(status, 0, 3);
        layout.SetColumnSpan(status, 3);
        var (hardware, copyHardware) = AddIdentifier("HWID", "MonitorHardwareId", 1);
        var (instance, copyInstance) = AddIdentifier("デバイスインスタンスID", "MonitorInstanceId", 2);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = SettingsForm.MakeButton("キャンセル", "CancelMonitorCapture");
        cancel.DialogResult = DialogResult.Cancel;
        var select = SettingsForm.MakeButton("選択", "ConfirmMonitorCapture");
        select.DialogResult = DialogResult.OK;
        actions.Controls.AddRange([cancel, select]);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 3);
        AcceptButton = select;
        CancelButton = cancel;
        ActiveControl = monitors;
        monitors.SelectedIndexChanged += (_, _) => UpdateSelected();
        monitors.DoubleClick += (_, _) => { if (select.Enabled) select.PerformClick(); };
        UpdateSelected();

        (TextBox Field, Button Copy) AddIdentifier(string label, string name, int row)
        {
            layout.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            var field = new TextBox { Name = name, ReadOnly = true, Dock = DockStyle.Fill };
            var copy = SettingsForm.MakeButton("コピー", "Copy" + name);
            copy.Dock = DockStyle.Fill;
            copy.Click += (_, _) =>
            {
                try { copyId(field.Text); status.Text = $"{label}をコピーしました。"; }
                catch (System.Runtime.InteropServices.ExternalException) { status.Text = "コピーできません。もう一度お試しください。"; }
            };
            layout.Controls.Add(field, 1, row);
            layout.Controls.Add(copy, 2, row);
            return (field, copy);
        }

        void UpdateSelected()
        {
            var target = monitors.SelectedItem as ActiveCaptureMonitor;
            hardware.Text = target?.HardwareId ?? "";
            instance.Text = target?.InstanceId ?? "";
            copyHardware.Enabled = hardware.TextLength > 0;
            copyInstance.Enabled = instance.TextLength > 0;
            select.Enabled = target is not null && (!useHardware || target.HasHardwareIdentity);
            status.Text = displays.Count == 0 ? "接続中のモニターがありません。"
                : target is not null && useHardware && !target.HasHardwareIdentity
                    ? "このモニターのHWIDとデバイスインスタンスIDを確認できません。番号で選択してください。" : "";
        }
    }

    internal ActiveCaptureMonitor? SelectedMonitor => monitors.SelectedItem as ActiveCaptureMonitor;

    internal static ActiveCaptureMonitor? Pick(Form owner, IReadOnlyList<ActiveCaptureMonitor> displays, bool useHardware)
    {
        using var picker = new MonitorCapturePicker(displays, useHardware);
        return picker.ShowDialog(owner) == DialogResult.OK ? picker.SelectedMonitor : null;
    }
}

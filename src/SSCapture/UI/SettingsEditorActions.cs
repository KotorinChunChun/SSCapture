namespace SSCapture.UI;

internal static class SettingsEditorActions
{
    internal const int Height = 44;
    internal const int PresetListWidth = 264;
    internal const int PresetListGap = 12;
    internal const string MakeDefaultText = "★既定にする";

    internal static FlowLayoutPanel CreateRow(string name, Button add, Button duplicate, Button save, Button delete)
    {
        var row = new FlowLayoutPanel { Name = name, Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        Button[] buttons = [add, duplicate, save, delete];
        for (int index = 0; index < buttons.Length; index++)
        {
            var button = buttons[index];
            button.AutoSize = false;
            button.Dock = DockStyle.None;
            button.Size = new Size(104, 36);
            button.Margin = new Padding(0, 4, index == buttons.Length - 1 ? 0 : 8, 4);
        }
        row.Controls.AddRange(buttons);
        return row;
    }

    internal static Control CreatePresetRow(string name, Control list, Button add, Button duplicate, Button save, Button delete)
    {
        var row = CreateRow(name, add, duplicate, save, delete);
        void FitButtons()
        {
            if (list.Width <= 16) return;
            int gap = Math.Max(1, row.LogicalToDeviceUnits(8));
            int width = (list.Width - gap) / 2;
            row.SuspendLayout();
            foreach (Button button in row.Controls)
            {
                button.Width = width;
                var margin = button.Margin;
                margin.Right = button == add ? list.Width - width * 2 : button == delete ? 0 : gap;
                button.Margin = margin;
            }
            row.ResumeLayout();
        }
        list.SizeChanged += (_, _) => FitButtons();
        row.SizeChanged += (_, _) => FitButtons();
        row.DpiChangedAfterParent += (_, _) => FitButtons();
        FitButtons();
        return row;
    }

    internal static Button CreateButton(string text, string name, Action action, ButtonRole role = ButtonRole.Secondary)
    {
        var button = SettingsForm.MakeButton(text, name, role);
        button.Click += (_, _) => action();
        return button;
    }

    internal static Control WithComparison(Button shortcut, string name, Action? compare)
    {
        if (compare is null) return shortcut;
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        row.ColumnStyles.Add(new(SizeType.Percent, 66));
        row.ColumnStyles.Add(new(SizeType.Percent, 34));
        var button = CreateButton("差分を比較", name, compare);
        shortcut.Dock = button.Dock = DockStyle.Fill;
        shortcut.Margin = new Padding(0, 0, 6, 0);
        button.Margin = Padding.Empty;
        row.Controls.Add(shortcut, 0, 0);
        row.Controls.Add(button, 1, 0);
        return row;
    }

    internal static void AddDefaultButton(TableLayoutPanel listColumn, string name, Action action)
    {
        var button = CreateDefaultButton(name, action);
        button.Dock = DockStyle.Fill;
        listColumn.Controls.Add(button, 0, 1);
    }

    internal static Button CreateDefaultButton(string name, Action action)
    {
        var button = CreateButton(MakeDefaultText, name, action);
        button.Margin = new Padding(0, 4, 0, 0);
        return button;
    }
}

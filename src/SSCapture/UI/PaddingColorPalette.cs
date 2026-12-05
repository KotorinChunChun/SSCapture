namespace SSCapture.UI;

internal sealed class PaddingColorPalette : BrandedForm
{
    internal Color SelectedColor { get; private set; }

    internal PaddingColorPalette(Color current) : base("外側の余白色")
    {
        SelectedColor = current;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(354, 222);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12) };
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        var palette = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 3, Margin = Padding.Empty };
        for (int i = 0; i < palette.ColumnCount; i++) palette.ColumnStyles.Add(new(SizeType.Percent, 100f / palette.ColumnCount));
        for (int i = 0; i < palette.RowCount; i++) palette.RowStyles.Add(new(SizeType.Percent, 100f / palette.RowCount));
        foreach (Color color in new[]
        {
            Color.White, Color.Gainsboro, Color.Gray, Color.Black, Color.Ivory, Color.Wheat,
            Color.Salmon, Color.Red, Color.Orange, Color.Gold, Color.GreenYellow, Color.Green,
            Color.PaleTurquoise, Color.Teal, Color.SkyBlue, Color.RoyalBlue, Color.Plum, Color.Purple
        })
        {
            string hex = Hex(color);
            var swatch = new Button
            {
                Name = "PaddingColor" + hex[1..], AccessibleName = hex, Text = color.ToArgb() == current.ToArgb() ? "✓" : "",
                BackColor = color, ForeColor = TextColor(color), FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, UseVisualStyleBackColor = false
            };
            swatch.Click += (_, _) => { SelectedColor = color; DialogResult = DialogResult.OK; };
            palette.Controls.Add(swatch);
        }
        var cancel = SettingsForm.MakeButton("キャンセル", "CancelPaddingColor");
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        cancel.Width = 116;
        CancelButton = cancel;
        layout.Controls.Add(palette, 0, 0);
        layout.Controls.Add(cancel, 0, 1);
        Controls.Add(layout);
    }

    internal static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    internal static Color TextColor(Color color) => color.R * 299 + color.G * 587 + color.B * 114 < 125_000 ? Color.White : Color.Black;
}

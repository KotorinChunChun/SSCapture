using SSCapture.Capture;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class PresetComparisonForm : BrandedForm
{
    private sealed record Choice(string Name, (string Label, string Value)[] Values, bool Default)
    {
        public override string ToString() => Default ? "★ " + Name : Name;
    }

    internal PresetComparisonForm(AppSettings settings, bool input)
        : base(input ? "入力プリセットの比較" : "出力プリセットの比較")
    {
        Name = "PresetComparison";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(850, 535);
        MinimumSize = new Size(620, 370);

        Choice[] choices = input
            ? settings.SavedRegions.Select(p => new Choice(p.Name, InputValues(p), p.IsDefault)).ToArray()
            : settings.CapturePresets.Select(p => new Choice(p.Name, OutputValues(p, settings), p.IsDefault)).ToArray();
        var left = MakeSelector("PresetComparisonLeft", "比較元", choices);
        var right = MakeSelector("PresetComparisonRight", "比較先", choices);
        var pairs = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Margin = Padding.Empty };
        pairs.ColumnStyles.Add(new(SizeType.AutoSize));
        pairs.ColumnStyles.Add(new(SizeType.Percent, 50));
        pairs.ColumnStyles.Add(new(SizeType.AutoSize));
        pairs.ColumnStyles.Add(new(SizeType.Percent, 50));
        pairs.Controls.Add(new Label { Text = "比較元", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        pairs.Controls.Add(left, 1, 0);
        pairs.Controls.Add(new Label { Text = "比較先", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(12, 3, 3, 3) }, 2, 0);
        pairs.Controls.Add(right, 3, 0);

        var results = new DataGridView { Name = "PresetDifferences", Dock = DockStyle.Fill, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, BackgroundColor = SystemColors.Window,
            ColumnHeadersHeight = 32, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing };
        results.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        results.Columns.Add("Item", "設定項目");
        results.Columns.Add("Before", "比較元");
        results.Columns.Add("After", "比較先");
        results.Columns[0].FillWeight = 58;
        foreach (DataGridViewColumn column in results.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;

        var showSame = new CheckBox { Name = "ShowEqualPresetValues", Text = "一致する項目も表示する", AutoSize = true };
        var status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        var close = SettingsForm.MakeButton("閉じる", "ClosePresetComparison");
        close.DialogResult = DialogResult.Cancel;
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(close, 1, 0);
        CancelButton = close;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new(12) };
        root.RowStyles.Add(new(SizeType.Absolute, 36));
        root.RowStyles.Add(new(SizeType.Absolute, 28));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Absolute, 44));
        root.Controls.Add(pairs, 0, 0);
        root.Controls.Add(showSame, 0, 1);
        root.Controls.Add(results, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);

        left.SelectedIndex = Array.FindIndex(choices, choice => choice.Default);
        if (left.SelectedIndex < 0 && choices.Length > 0) left.SelectedIndex = 0;
        right.SelectedIndex = choices.Length == 0 ? -1 : choices.Length == 1 || left.SelectedIndex != 0 ? 0 : 1;
        left.SelectedIndexChanged += (_, _) => RefreshRows();
        right.SelectedIndexChanged += (_, _) => RefreshRows();
        showSame.CheckedChanged += (_, _) => RefreshRows();
        RefreshRows();

        void RefreshRows()
        {
            results.Rows.Clear();
            if (left.SelectedItem is not Choice first || right.SelectedItem is not Choice second)
            {
                status.Text = "比較するプリセットを選んでください。";
                return;
            }
            int differences = 0;
            foreach (var (a, b) in first.Values.Zip(second.Values))
            {
                bool changed = a.Value != b.Value;
                if (changed) differences++;
                if (changed || showSame.Checked) results.Rows.Add(a.Label, a.Value, b.Value);
            }
            status.Text = differences == 0 ? "設定値に差分はありません。" : $"差分 {differences} 件";
            results.ClearSelection();
        }
    }

    private static ComboBox MakeSelector(string name, string label, Choice[] choices)
    {
        var combo = new ComboBox { Name = name, AccessibleName = label, Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(choices);
        return combo;
    }

    private static (string, string)[] InputValues(SavedRegion p) =>
    [
        ("通常撮影の既定", Toggle(p.IsDefault)),
        ("撮影モード", p.UseFixedCoordinates ? "固定位置とサイズ"
            : p.Mode == CaptureMode.Monitor ? MonitorCaptureTarget.ModeLabel : SettingsForm.ModeName(p.Mode)),
        ("位置と寸法", p.UseFixedCoordinates ? FormatBounds(p.Bounds) : p.Mode == CaptureMode.FixedRegion ? Dimensions(p.Bounds.Size) : "—"),
        ("基点", p.FixedAnchor.Label()),
        ("対象アプリ", p.Application is { } app ? $"{app.Name}（{app.Executable}）" : "—"),
        ("対象モニター", p.Monitor is { } monitor ? monitor.Number is int number ? $"画面{number}" : $"{monitor.HardwareId}\n{monitor.InstanceId}" : "—"),
        ("配置基準のモニター", p.UseFixedCoordinates ? p.AnchorIdentity ?? "複数モニター" : "—"),
        ("モニター内の相対座標", p.AnchorIdentity is null ? "—" : FormatBounds(p.RelativeBounds)),
        ("登録時の画面配置", !p.UseFixedCoordinates ? "—" : string.Join("\n", p.Layout.OrderBy(d => d.Identity, StringComparer.Ordinal)
            .Select(d => $"{d.Name}（{d.Identity}） {FormatBounds(d.Bounds)} / {d.DpiX}×{d.DpiY} DPI"))),
        ("撮影開始時の画面固定", Toggle(p.FreezeFrame)),
        ("撮影開始タイマー", CaptureDelay.Label(p.StartDelay)),
        ("カーソルを含める", Toggle(p.IncludeCursor)),
        ("矩形の選択方法", p.SelectionMethod switch { CaptureSelectionMethod.TwoClicks => "2点クリック",
            CaptureSelectionMethod.TwoClicksAdjust => "2点クリック（確定前に調整）", _ => "ドラッグ" }),
        ("画像の余白", $"{p.PaddingPixels} px"),
        ("PCの再生音を録音", Toggle(p.RecordSystemAudio)),
        ("マイクを録音", Toggle(p.RecordMicrophone)),
        ("マイク", string.IsNullOrEmpty(p.MicrophoneDeviceId) ? "既定のマイク" : p.MicrophoneDeviceId)
    ];

    private static (string, string)[] OutputValues(CapturePreset p, AppSettings settings) =>
    [
        ("通常撮影の既定", Toggle(p.IsDefault)),
        ("クリップボードへコピー", Toggle(p.Destination.HasFlag(OutputDestination.Clipboard))),
        ("ファイル保存", Toggle(p.Destination.HasFlag(OutputDestination.File))),
        ("外部アプリで開く", Toggle(p.Destination.HasFlag(OutputDestination.ExternalApp))),
        ("ピン留め表示", Toggle(p.Destination.HasFlag(OutputDestination.Pinned))),
        ("撮影時の設定情報を書き出す", Toggle(p.Destination.HasFlag(OutputDestination.SettingsJson))),
        ("コピーする内容", p.ClipboardContent switch { StillClipboardContent.Text => "文字", StillClipboardContent.Tsv => "表（TSV）",
            StillClipboardContent.FilePath => "ファイルパス", _ => "画像" }),
        ("静止画の減色", p.ColorDepth switch { ScreenshotColorDepth.Indexed8 => "256色（8ビット）",
            ScreenshotColorDepth.Indexed4 => "16色（4ビット）", _ => "原色" }),
        ("外側の余白幅", p.WhitePaddingPixels is int padding ? $"{padding} px" : "旧入力プリセットの余白幅を使用"),
        ("外側の余白色", PaddingColorPalette.Hex(ScreenshotPadding.ResolveColor(p.PaddingColorArgb))),
        ("内側を切り抜く", $"上 {p.WindowCrop.Top}、下 {p.WindowCrop.Bottom}、左 {p.WindowCrop.Left}、右 {p.WindowCrop.Right} px"),
        ("保存フォルダ", p.SaveDirectory),
        ("命名パターン", p.FileNamePattern),
        ("OCRの区切り文字", p.OcrSeparator),
        ("保存後にフォルダを開く", Toggle(p.OpenFolderAfterSave)),
        ("画像の外部アプリ", AppName(p.ImageEditorId, settings.ImageEditors)),
        ("動画の外部アプリ", AppName(p.VideoEditorId, settings.VideoEditors)),
        ("撮影情報の記録", p.MetadataMode switch { CaptureMetadataMode.PngXmp => "PNG内XMP", CaptureMetadataMode.Json => "別JSON",
            CaptureMetadataMode.Both => "PNG内XMPと別JSON", _ => "記録しない" })
    ];

    private static string FormatBounds(Rectangle bounds) => $"({bounds.X}, {bounds.Y})　{Dimensions(bounds.Size)}";
    private static string Dimensions(Size size) => $"{size.Width} × {size.Height} px";
    private static string Toggle(bool enabled) => enabled ? "ON" : "OFF";
    private static string AppName(string? id, IEnumerable<ExternalApplication> apps) =>
        string.IsNullOrEmpty(id) ? "指定なし" : apps.FirstOrDefault(app => app.Id == id)?.Name ?? $"登録なし（{id}）";
}

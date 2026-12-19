using System.Drawing.Drawing2D;
using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class HistoryForm : BrandedForm
{
    private readonly CaptureHistory history;
    private readonly ListBox list;
    private readonly PictureBox picture;
    private readonly Label details, status;
    private readonly Button copyButton, editButton, removeButton, clearButton;
    private readonly ContextMenuStrip editMenu = new() { Name = "HistoryEditMenu" };
    private readonly ContextMenuStrip fileMenu = new() { Name = "HistoryFileMenu" };
    private readonly ContextMenuStrip ocrMenu = new() { Name = "HistoryOcrMenu" };
    private readonly CancellationTokenSource formLifetime = new();
    private readonly Button? ocrButton;
    private readonly Button? registerPresetButton;
    private readonly ToolTip tips = new();
    private readonly Func<Guid, Control, CancellationToken, Task<string>>? drag;
    private bool operating, refreshing, disposedResources;
    private Point? dragOrigin;
    private Guid dragId;
    private Control? dragSource;
    private CancellationTokenSource? dragGesture;

    public HistoryForm(CaptureHistory history, Func<Guid, Task<string>> copy,
        Func<IReadOnlyList<ExternalApplication>> applications, Func<Guid, string, Task<string>> editWithApplication,
        Func<Guid, Control, CancellationToken, Task<string>>? drag = null,
        Func<Guid, bool, CancellationToken, Task<string>>? copyOcr = null,
        Func<Guid, Task<string>>? registerPreset = null,
        Action<string>? revealFile = null, Action<string>? copyPath = null)
        : base("撮影履歴")
    {
        this.history = history;
        this.drag = drag;
        Name = "HistoryForm";
        MinimizeBox = MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(247, 249, 251);
        ForeColor = Color.FromArgb(28, 37, 47);
        ClientSize = new Size(1000, 626);
        MinimumSize = new Size(920, 570);
        StartPosition = FormStartPosition.CenterScreen;
        var root = new TableLayoutPanel { Name = "HistoryLayout", Dock = DockStyle.Fill, Padding = new Padding(12),
            ColumnCount = 1, RowCount = 3 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Controls.Add(root);
        var body = new TableLayoutPanel { Name = "HistoryBody", Dock = DockStyle.Fill, ColumnCount = 2,
            RowCount = 1, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 332));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(body, 0, 0);
        list = new ListBox { Name = "HistoryEntries", Dock = DockStyle.Fill, IntegralHeight = false,
            SelectionMode = SelectionMode.MultiExtended,
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 80, Margin = new Padding(0, 0, 10, 0) };
        body.Controls.Add(list, 0, 0);
        var preview = new TableLayoutPanel { Name = "HistoryPreviewPanel", Dock = DockStyle.Fill,
            ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        preview.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        preview.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        preview.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        body.Controls.Add(preview, 1, 0);
        picture = new PictureBox { Name = "HistoryPreview", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(224, 229, 234), BorderStyle = BorderStyle.FixedSingle, Margin = Padding.Empty };
        if (drag is not null)
        {
            EnableDrag(list);
            EnableDrag(picture);
            tips.SetToolTip(list, DragTip);
        }
        preview.Controls.Add(picture, 0, 0);
        details = new Label { Name = "HistoryDetails", Dock = DockStyle.Fill, AutoEllipsis = true,
            Padding = new Padding(0, 5, 0, 0) };
        preview.Controls.Add(details, 0, 1);
        status = new Label { Name = "HistoryStatus", Dock = DockStyle.Fill, AutoEllipsis = true,
            Padding = new Padding(0, 6, 0, 0) };
        var statusRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusRow.Controls.Add(status, 0, 0);
        root.Controls.Add(statusRow, 0, 1);
        if (registerPreset is not null)
        {
            registerPresetButton = Button("入力プリセットに登録", "RegisterHistoryPreset", 188, ButtonRole.Secondary);
            registerPresetButton.AccessibleDescription = "撮影時の座標を固定位置とサイズとして登録します。";
            tips.SetToolTip(registerPresetButton, registerPresetButton.AccessibleDescription);
            registerPresetButton.Click += async (_, _) => await SendAsync(registerPreset);
            statusRow.Controls.Add(registerPresetButton, 1, 0);
        }
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Margin = Padding.Empty };
        var close = Button("閉じる", "CloseHistory", 100, ButtonRole.Neutral);
        close.Click += (_, _) => Close();
        clearButton = Button("履歴を消去", "ClearHistory", 138, ButtonRole.Danger);
        clearButton.Click += (_, _) => ClearHistory();
        tips.SetToolTip(clearButton, "一覧と履歴用の画像を消去します。撮影時に保存したファイルは残ります。");
        removeButton = Button("選択項目を削除", "RemoveHistorySelection", 144, ButtonRole.Danger);
        removeButton.Click += (_, _) => RemoveSelected();
        editButton = Button("画像編集アプリを選ぶ ▾", "EditHistoryImage", 212, ButtonRole.Secondary);
        editButton.ContextMenuStrip = editMenu;
        editButton.Click += (_, _) => editMenu.Show(editButton, new Point(0, editButton.Height));
        editMenu.Opening += (_, e) =>
        {
            while (editMenu.Items.Count > 0) editMenu.Items[0].Dispose();
            if (operating || SelectedImage is not Item target || picture.Image is null) { e.Cancel = true; return; }
            var apps = applications();
            if (apps.Count == 0)
            {
                SetStatus("設定の「外部アプリ」で画像編集アプリを登録してください。");
                e.Cancel = true;
                return;
            }
            foreach (var app in apps)
            {
                string appId = app.Id;
                var choice = new ToolStripMenuItem { Text = app.Name.Replace("&", "&&"), Name = appId };
                choice.Click += async (_, _) =>
                {
                    if (SelectedImage?.Entry.Id == target.Entry.Id)
                        await SendAsync(id => editWithApplication(id, appId));
                };
                editMenu.Items.Add(choice);
            }
            e.Cancel = false;
        };
        copyButton = Button("再コピー", "CopyHistoryImage", 124, ButtonRole.Primary);
        copyButton.Click += async (_, _) => await SendAsync(copy);
        buttons.Controls.AddRange([close, clearButton, removeButton, editButton]);
        if (copyOcr is not null)
        {
            ocrButton = Button("OCRコピー ▾", "CopyHistoryOcr", 120, ButtonRole.Secondary);
            AddOcrItem("文字をコピー", "HistoryCopyText", false);
            AddOcrItem("表をコピー", "HistoryCopyTable", true);
            ocrMenu.Opening += (_, e) => e.Cancel = operating || SelectedImage is null || picture.Image is null;
            ocrButton.Click += (_, _) => ocrMenu.Show(ocrButton, new Point(0, ocrButton.Height));
            picture.ContextMenuStrip = ocrMenu;
            buttons.Controls.Add(ocrButton);

            void AddOcrItem(string label, string name, bool asTable)
            {
                var item = new ToolStripMenuItem(label) { Name = name };
                item.Click += async (_, _) => await SendAsync(id => copyOcr(id, asTable, formLifetime.Token));
                ocrMenu.Items.Add(item);
            }
        }
        buttons.Controls.Add(copyButton);
        root.Controls.Add(buttons, 0, 2);
        CancelButton = close;
        list.DrawItem += DrawEntry;
        ConfigureFileMenu(revealFile ?? (path => ExplorerSelection.Open(path)),
            copyPath ?? (path => Clipboard.SetText(path, TextDataFormat.UnicodeText)));
        list.SelectedIndexChanged += (_, _) => { if (!refreshing && !disposedResources) LoadPreview(); };
        HandleCreated += (_, _) => UpdateRowHeight();
        DpiChanged += (_, _) => UpdateRowHeight();
        history.ImageAdded += RefreshAfterCapture;
        RefreshEntries();
    }

    private void ConfigureFileMenu(Action<string> revealFile, Action<string> copyPath)
    {
        var reveal = new ToolStripMenuItem("保存ファイルを表示") { Name = "HistoryRevealFile" };
        var copy = new ToolStripMenuItem("ファイルパスをコピー") { Name = "HistoryCopyPath" };
        fileMenu.Items.Add(reveal);
        fileMenu.Items.Add(copy);
        list.ContextMenuStrip = fileMenu;
        list.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || operating) return;
            int row = list.IndexFromPoint(e.Location);
            if (row < 0 || !list.GetItemRectangle(row).Contains(e.Location)) { list.ClearSelected(); return; }
            if (list.GetSelected(row)) return;
            list.ClearSelected();
            list.SetSelected(row, true);
        };
        Guid? target = null;
        fileMenu.Opening += (_, e) =>
        {
            target = operating ? null : SelectedImage?.Entry.Id;
            e.Cancel = target is null;
            reveal.Enabled = copy.Enabled = target is Guid id && SavedFile(id) is not null;
        };
        reveal.Click += async (_, _) => await ExecuteAsync(revealFile, "保存ファイルを表示しました。");
        copy.Click += async (_, _) => await ExecuteAsync(copyPath, "ファイルパスをコピーしました。");

        string? SavedFile(Guid id)
        {
            string? path = history.Find(id)?.SavedPath;
            return path is not null && Path.IsPathFullyQualified(path) && File.Exists(path) ? path : null;
        }

        Task ExecuteAsync(Action<string> action, string message)
        {
            // メニュー表示中の履歴追加、期限切れ、ドラッグ移動を考慮し、行番号や古いパスを使わない。
            if (target is not Guid id || SelectedImage?.Entry.Id != id) return Task.CompletedTask;
            return RunActionAsync(id, _ =>
            {
                string path = SavedFile(id) ?? throw new FileNotFoundException("保存ファイルが見つかりません。");
                action(path);
                return Task.FromResult(message);
            }, lockList: true);
        }
    }

    private void RefreshAfterCapture()
    {
        if (!IsHandleCreated) return;
        try { BeginInvoke(RefreshEntries); }
        catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed) { }
    }

    internal void RefreshEntries()
    {
        if (IsDisposed || disposedResources) return;
        var selected = list.SelectedItems.Cast<Item>().Select(item => item.Entry.Id).ToHashSet();
        var existing = list.Items.Cast<Item>().ToDictionary(item => item.Entry.Id);
        bool selectFallback = existing.Count == 0 || selected.Count > 0;
        int top = list.Items.Count == 0 ? 0 : list.TopIndex;
        Guid? topId = top > 0 && top < list.Items.Count ? ((Item)list.Items[top]).Entry.Id : null;
        refreshing = true;
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            foreach (HistoryEntry entry in history.Entries)
            {
                if (existing.Remove(entry.Id, out var previous))
                    list.Items.Add(new Item(entry, previous.Thumbnail));
                else
                {
                    using Bitmap? image = history.CloneImage(entry.Id);
                    if (image is not null) list.Items.Add(new Item(entry, Thumbnail(image)));
                }
            }
            for (int index = 0; index < list.Items.Count; index++)
            {
                var id = ((Item)list.Items[index]).Entry.Id;
                if (selected.Contains(id)) list.SetSelected(index, true);
                if (id == topId) top = index;
            }
            if (selectFallback && list.SelectedItems.Count == 0 && list.Items.Count > 0)
                list.SetSelected(0, true);
            if (list.Items.Count > 0) list.TopIndex = Math.Min(top, list.Items.Count - 1);
        }
        finally
        {
            foreach (var item in existing.Values) item.Thumbnail.Dispose();
            list.EndUpdate();
            refreshing = false;
        }
        if (!operating) SetStatus(list.Items.Count == 0 ? "撮影履歴はありません。" : $"撮影履歴 {list.Items.Count}枚");
        LoadPreview();
    }

    private Item? SelectedImage => list.SelectedItems.Count == 1 ? list.SelectedItem as Item : null;

    private void LoadPreview()
    {
        Image? previous = picture.Image;
        picture.Image = null; previous?.Dispose();
        if (SelectedImage is not Item selected) { details.Text = ""; UpdateButtons(); return; }
        Bitmap? image = history.CloneImage(selected.Entry.Id);
        picture.Image = image;
        if (image is null)
        {
            details.Text = "この画像は履歴から解放されています。";
            SetStatus("履歴を開き直すと最新の一覧に更新します。");
        }
        else
        {
            HistoryEntry entry = selected.Entry;
            var (stored, expiresAt) = history.RetentionFor(entry);
            string expiration = expiresAt is { } until ? $"　保持期限 {until.ToLocalTime():yyyy/MM/dd HH:mm:ss}" : "　保持期限なし";
            details.Text = $"{entry.CapturedAt:yyyy/MM/dd HH:mm:ss}　{entry.Size.Width} × {entry.Size.Height} px\n"
                + (stored ? "履歴をディスクに保存済み" : "履歴はメモリー内のみ") + expiration
                + (entry.SavedPath is null ? "" : "\n撮影ファイル " + entry.SavedPath);
        }
        UpdateButtons();
    }

    private const string DragTip = "フォルダへドラッグして移動。Ctrlを押すとコピー。対応アプリへドロップして開きます。";

    private void EnableDrag(Control source)
    {
        source.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || operating) return;
            CancelDrag();
            Item? item;
            if (source == list)
            {
                int row = list.IndexFromPoint(e.Location);
                item = row >= 0 && list.GetItemRectangle(row).Contains(e.Location) ? (Item)list.Items[row] : null;
            }
            else
                item = picture.Image is not null ? SelectedImage : null;
            if (item is null) return;
            dragGesture = new();
            dragOrigin = e.Location;
            dragId = item.Entry.Id;
            dragSource = source;
        };
        source.MouseMove += DragAsync;
        source.MouseUp += (_, e) => { if (source == dragSource && e.Button == MouseButtons.Left) CancelDrag(); };
        source.MouseCaptureChanged += (_, _) => { if (source == dragSource && !source.Capture) CancelDrag(); };
    }

    private async void DragAsync(object? sender, MouseEventArgs e)
    {
        if (drag is null || dragSource is not Control source || sender != source
            || dragOrigin is not Point origin || dragGesture is null || e.Button != MouseButtons.Left
            || !NotificationFileDrag.DragThresholdReached(origin, e.Location, SystemInformation.DragSize)) return;
        dragOrigin = null;
        CancellationToken gesture = dragGesture.Token;
        try { await RunActionAsync(dragId, id => drag(id, source, gesture), lockList: false); }
        finally { CancelDrag(); }
    }

    private void CancelDrag()
    {
        dragOrigin = null;
        dragSource = null;
        dragGesture?.Cancel();
        dragGesture?.Dispose();
        dragGesture = null;
    }

    internal Task SendAsync(Func<Guid, Task<string>> action) =>
        SelectedImage is Item selected ? RunActionAsync(selected.Entry.Id, action, lockList: true) : Task.CompletedTask;

    private async Task RunActionAsync(Guid id, Func<Guid, Task<string>> action, bool lockList)
    {
        if (operating) return;
        if (history.Find(id) is null)
        { RefreshEntries(); SetStatus("この画像は履歴から解放されています。", true); return; }
        operating = true;
        if (lockList) list.Enabled = false;
        UpdateButtons(); SetStatus("処理中…");
        string? result = null;
        bool error = false;
        try { result = await action(id); }
        catch (Exception ex) { result = ex.Message; error = true; }
        finally
        {
            operating = false;
            if (!IsDisposed && !disposedResources)
            {
                if (lockList) list.Enabled = true;
                UpdateButtons();
                SetStatus(result ?? "処理が完了しました。", error);
            }
        }
    }

    private void ClearHistory()
    {
        if (operating) return;
        history.Clear(); RefreshEntries();
        SetStatus("メモリー内の履歴を消去しました。保存済みファイルは残っています。");
    }

    private void RemoveSelected()
    {
        if (operating || list.SelectedItems.Count == 0) return;
        int removed = history.Remove(list.SelectedItems.Cast<Item>().Select(item => item.Entry.Id));
        RefreshEntries();
        SetStatus($"選択した履歴を{removed}枚削除しました。保存済みファイルは残っています。");
    }

    private void UpdateButtons()
    {
        bool selected = SelectedImage is not null && picture.Image is not null;
        copyButton.Enabled = editButton.Enabled = !operating && selected;
        if (ocrButton is not null) ocrButton.Enabled = !operating && selected;
        if (registerPresetButton is not null)
            registerPresetButton.Enabled = !operating && selected && SelectedImage?.Entry.CaptureBounds is { Width: > 0, Height: > 0 };
        removeButton.Enabled = !operating && list.SelectedItems.Count > 0;
        clearButton.Enabled = !operating && list.Items.Count > 0;
        bool canDrag = !operating && selected && drag is not null;
        picture.Cursor = canDrag ? Cursors.Hand : Cursors.Default;
        tips.SetToolTip(picture, canDrag ? DragTip : null);
    }

    private void DrawEntry(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var item = (Item)list.Items[e.Index];
        int padding = Math.Max(4, 4 * DeviceDpi / 96), imageWidth = 96 * DeviceDpi / 96;
        var thumb = new Rectangle(e.Bounds.X + padding, e.Bounds.Y + padding, imageWidth, e.Bounds.Height - padding * 2);
        e.Graphics.DrawImage(item.Thumbnail, thumb);
        var text = new Rectangle(thumb.Right + padding, e.Bounds.Y + padding,
            Math.Max(1, e.Bounds.Right - thumb.Right - padding * 2), e.Bounds.Height - padding * 2);
        Color color = (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : ForeColor;
        string value = $"{item.Entry.CapturedAt:MM/dd HH:mm:ss}\n{item.Entry.Size.Width} × {item.Entry.Size.Height} px\n"
            + item.StorageLabel;
        TextRenderer.DrawText(e.Graphics, value, Font, text, color,
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
        e.DrawFocusRectangle();
    }

    private void UpdateRowHeight() => list.ItemHeight = Math.Max(80 * DeviceDpi / 96, Font.Height * 3 + 8 * DeviceDpi / 96);

    private static Bitmap Thumbnail(Bitmap image)
    {
        var thumbnail = new Bitmap(128, 96);
        using Graphics graphics = Graphics.FromImage(thumbnail);
        graphics.Clear(Color.White);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float ratio = Math.Min(thumbnail.Width / (float)image.Width, thumbnail.Height / (float)image.Height);
        float width = image.Width * ratio, height = image.Height * ratio;
        graphics.DrawImage(image, (thumbnail.Width - width) / 2, (thumbnail.Height - height) / 2, width, height);
        return thumbnail;
    }

    private void ReleaseItems()
    {
        Item[] old = list.Items.Cast<Item>().ToArray();
        list.Items.Clear();
        foreach (Item item in old) item.Thumbnail.Dispose();
    }
    private static Button Button(string text, string name, int width, ButtonRole role)
    {
        var button = new Button { Text = text, Name = name, Width = width, Height = 36, Margin = new Padding(3) };
        ButtonTheme.Apply(button, role);
        return button;
    }
    private void SetStatus(string text, bool error = false)
    { status.Text = text; status.ForeColor = error ? Color.FromArgb(166, 35, 35) : Color.FromArgb(50, 74, 82); }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposedResources)
        {
            disposedResources = true;
            history.ImageAdded -= RefreshAfterCapture;
            CancelDrag();
            formLifetime.Cancel();
            formLifetime.Dispose();
            ocrMenu.Dispose();
            fileMenu.Dispose();
            editMenu.Dispose();
            tips.Dispose();
            ReleaseItems();
            Image? image = picture.Image; picture.Image = null; image?.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record Item(HistoryEntry Entry, Bitmap Thumbnail)
    {
        internal string StorageLabel => Entry.SavedPath is null ? "履歴のみ" : "画像ファイル保存済み";
        public override string ToString() => $"{Entry.CapturedAt:yyyy/MM/dd HH:mm:ss}　{Entry.Size.Width} × {Entry.Size.Height} px　{StorageLabel}";
    }
}

using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class PresetCaptureShortcutEditor : UserControl
{
    private readonly List<PresetCaptureShortcut> rows;
    private readonly DataGridView list = new()
    {
        Name = "PresetCaptureShortcuts", Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, AllowUserToResizeRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            Alignment = DataGridViewContentAlignment.MiddleLeft, Padding = new Padding(0, 4, 0, 4)
        }
    };
    private readonly HotkeyEditor key = new("PresetCaptureShortcut", "") { Dock = DockStyle.Fill, AccessibleName = "ショートカットキー" };
    private readonly ComboBox intent = PresetChoice("ShortcutCaptureIntent", "撮影種別");
    private readonly ComboBox input = PresetChoice("ShortcutInputPreset", "入力プリセット");
    private readonly ComboBox output = PresetChoice("ShortcutOutputPreset", "出力プリセット");
    private readonly Button duplicate, remove, store;
    private readonly GroupBox group;
    private readonly Label conflict = new() { Name = "ShortcutConflict", AutoEllipsis = true, Dock = DockStyle.Fill, ForeColor = Color.DarkRed };
    private readonly Label multiKey = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText };
    private PresetItem[] inputs = [], outputs = [];
    private string? defaultInput, defaultOutput;
    private bool loading;
    private bool adobePhotosDetected;
    private int[] selected = [];
    private string? validationError;
    private string? initialInput, initialOutput;

    internal PresetCaptureShortcutEditor(PresetCaptureShortcut[] shortcuts, Action save)
    {
        Dock = DockStyle.Fill;
        rows = shortcuts.ToList();
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        layout.Controls.Add(list, 0, 0);

        group = new GroupBox { Name = "SelectedShortcutAssignment", Text = "選択した割り当ての編集", Dock = DockStyle.Fill,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 6, 8, 8) };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 5, Margin = Padding.Empty };
        foreach (int width in new[] { 20, 40, 40 })
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, SettingsEditorActions.Height));
        group.Controls.Add(fields);
        layout.Controls.Add(group, 0, 1);

        string[] labels = ["ショートカットキー", "撮影種別", "入力プリセット", "出力プリセット"];
        for (int column = 0; column < labels.Length; column++)
        {
            int index = list.Columns.Add("PresetCaptureColumn" + column, labels[column]);
            list.Columns[index].SortMode = DataGridViewColumnSortMode.NotSortable;
            fields.Controls.Add(new Label { Name = "PresetCaptureFieldLabel" + column, Text = labels[column], AutoSize = true },
                Math.Max(0, column - 1), column == 0 ? 0 : 2);
        }
        fields.Controls.Add(conflict, 1, 0);
        fields.SetColumnSpan(conflict, 2);
        var keyField = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        keyField.Controls.AddRange([key, multiKey]);
        fields.Controls.Add(keyField, 0, 1);
        fields.SetColumnSpan(keyField, 3);
        intent.Items.AddRange(["静止画", "録画"]);
        fields.Controls.Add(intent, 0, 3);
        fields.Controls.Add(input, 1, 3);
        fields.Controls.Add(output, 2, 3);

        var add = SettingsEditorActions.CreateButton("追加", "AddPresetCaptureShortcut",
            () => AddDraft(new("", initialInput, initialOutput) { SelectRangeWithDefaultInput = true }));
        duplicate = SettingsEditorActions.CreateButton("複製", "DuplicatePresetCaptureShortcut", () =>
        {
            if (selected.Length == 1) AddDraft(rows[selected[0]] with { Key = "" });
        });
        store = SettingsEditorActions.CreateButton("保存", "SavePresetCaptureShortcuts", save, ButtonRole.Primary);
        remove = SettingsEditorActions.CreateButton("削除", "DeletePresetCaptureShortcut", () =>
        {
            if (selected.Length != 1) return;
            int index = selected[0];
            rows.RemoveAt(index);
            RefreshRows(Math.Min(index, rows.Count - 1));
        }, ButtonRole.Danger);
        var buttons = SettingsEditorActions.CreateRow("ShortcutAssignmentActions", add, duplicate, store, remove);
        fields.Controls.Add(buttons, 0, 4);
        fields.SetColumnSpan(buttons, 3);

        list.SelectionChanged += (_, _) =>
        {
            if (!loading) ReadSelection();
        };
        key.ValueChanged += (_, _) => UpdateRow();
        intent.SelectedIndexChanged += (_, _) => UpdateRow();
        input.SelectedIndexChanged += (_, _) => UpdateRow();
        output.SelectedIndexChanged += (_, _) => UpdateRow(changeOutput: true);
        RefreshRows(rows.Count > 0 ? 0 : -1);
    }

    private void AddDraft(PresetCaptureShortcut row)
    {
        rows.Add(row);
        RefreshRows(rows.Count - 1);
        key.SelectNextControl(null, true, true, true, false);
    }

    internal event EventHandler? DraftChanged;

    internal PresetCaptureShortcut[] Rows => rows.ToArray();

    internal void SetValidation(bool changed, string? error)
    {
        store.Enabled = changed;
        validationError = error;
        ShowConflict();
    }

    internal void SetAdobePhotosDetected(bool detected)
    {
        adobePhotosDetected = detected;
        ShowConflict();
    }

    internal void LoadRows(PresetCaptureShortcut[] replacements)
    {
        rows.Clear();
        rows.AddRange(replacements);
        RefreshRows(rows.Count > 0 ? 0 : -1);
    }

    internal void RefreshPresets(SavedRegion[] inputPresets, CapturePreset[] outputPresets)
    {
        inputs = inputPresets.Select(p => new PresetItem(p.Id, p.Name)).ToArray();
        outputs = outputPresets.Select(p => new PresetItem(p.Id, p.Name)).ToArray();
        defaultInput = inputPresets.FirstOrDefault(p => p.IsDefault)?.Id;
        defaultOutput = outputPresets.FirstOrDefault(p => p.IsDefault)?.Id;
        RefreshRows(selected.FirstOrDefault(-1), selected);
    }

    internal void OpenForPreset(string? inputId, string? outputId)
    {
        initialInput = inputId;
        initialOutput = outputId;
        int index = rows.FindIndex(row => inputId is not null ? row.InputPresetId == inputId : outputId is not null && row.OutputPresetId == outputId);
        if (index < 0 && inputId is not null && inputId == defaultInput)
            index = rows.FindIndex(row => row.InputPresetId is null);
        if (index < 0 && outputId is not null && outputId == defaultOutput)
            index = rows.FindIndex(row => row.OutputPresetId is null);
        RefreshRows(index >= 0 ? index : selected.FirstOrDefault(-1));
    }

    private void RefreshRows(int index, int[]? selection = null)
    {
        loading = true;
        try
        {
            list.Rows.Clear();
            foreach (var row in rows)
            {
                int rowIndex = list.Rows.Add(DisplayValues(row));
                SetTooltips(list.Rows[rowIndex], row);
            }
            list.CurrentCell = index >= 0 ? list.Rows[index].Cells[0] : null;
            if (index < 0 || selection is not null) list.ClearSelection();
            if (selection is not null)
                foreach (int selectedIndex in selection) list.Rows[selectedIndex].Selected = true;
        }
        finally { loading = false; }
        ReadSelection();
        DraftChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ReadSelection()
    {
        selected = list.SelectedRows.Cast<DataGridViewRow>().Select(row => row.Index).Order().ToArray();
        loading = true;
        try
        {
            bool multiple = selected.Length > 1;
            var row = selected.Length != 0 ? rows[selected[0]] : null;
            group.Text = selected.Length == 0 ? "選択した割り当ての編集" : $"{selected.Length}件を選択中";
            duplicate.Enabled = remove.Enabled = key.Enabled = intent.Enabled = input.Enabled = selected.Length == 1;
            output.Enabled = row is not null;
            key.Visible = !multiple;
            multiKey.Visible = multiple;
            if (multiple)
                multiKey.Text = HasMixedValues(candidate => candidate.Key)
                    ? "ショートカットキーは混在しています" : KeyDisplay.DraftBinding(row!.Key);
            key.Value = row?.Key ?? "";
            ShowConflict();
            if (intent.Items.Count > 2) intent.Items.RemoveAt(2);
            intent.SelectedIndex = row is null ? -1 : (int)row.Intent;
            if (HasMixedValues(candidate => candidate.Intent)) intent.SelectedIndex = intent.Items.Add("混在");
            SetChoices(input, inputs, row?.InputPresetId, HasMixedValues(candidate => candidate.InputPresetId));
            SetChoices(output, outputs, row?.OutputPresetId, HasMixedValues(candidate => (candidate.OutputPresetId, candidate.LegacyMonitorOutput, candidate.LegacyInstantOutput)));
        }
        finally { loading = false; }
    }

    private bool HasMixedValues<T>(Func<PresetCaptureShortcut, T> value) =>
        selected.Select(index => value(rows[index])).Distinct().Skip(1).Any();

    private void UpdateRow(bool changeOutput = false)
    {
        if (loading || selected.Length == 0 || ReferenceEquals(output.SelectedItem, PresetItem.Mixed)) return;
        string? outputId = (output.SelectedItem as PresetItem)?.Id;
        if (selected.Length > 1)
        {
            if (!changeOutput) return;
            foreach (int index in selected)
                UpdateDisplay(index, rows[index] with { OutputPresetId = outputId, LegacyMonitorOutput = false, LegacyInstantOutput = false });
            output.Items.Remove(PresetItem.Mixed);
        }
        else
        {
            int index = selected[0];
            var previous = rows[index];
            string? inputId = (input.SelectedItem as PresetItem)?.Id;
            var captureIntent = (CaptureIntent)intent.SelectedIndex;
            UpdateDisplay(index, previous with
            {
                Key = key.Value, InputPresetId = inputId, OutputPresetId = outputId, Intent = captureIntent,
                LegacyMonitorOutput = previous.LegacyMonitorOutput && captureIntent == CaptureIntent.Screenshot &&
                    inputId == previous.InputPresetId && outputId is null,
                LegacyInstantOutput = previous.LegacyInstantOutput && captureIntent == CaptureIntent.Screenshot && outputId is null
                    && (inputId is not null || !previous.SelectRangeWithDefaultInput)
            });
        }
        ShowConflict();
        DraftChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDisplay(int index, PresetCaptureShortcut row)
    {
        rows[index] = row;
        var values = DisplayValues(row);
        for (int column = 0; column < values.Length; column++) list.Rows[index].Cells[column].Value = values[column];
        SetTooltips(list.Rows[index], row);
    }

    private void ShowConflict()
    {
        conflict.Text = validationError ?? (adobePhotosDetected && selected.Any(index => rows[index].Key == "Win+Shift+S") ? "競合しています" : "");
        conflict.AccessibleDescription = conflict.Text;
    }

    private static void SetTooltips(DataGridViewRow displayRow, PresetCaptureShortcut row)
    {
        displayRow.Cells[2].ToolTipText = row.UsesNormalSelection ? "既定が固定座標でも選択画面を開きます。" : "";
        displayRow.Cells[3].ToolTipText = row.LegacyMonitorOutput ? "コピー・ファイル保存・撮影時の設定情報の既存設定を使います。"
            : row.LegacyInstantOutput ? "旧固定位置キーの即時出力（コピーとファイル保存）" : "";
    }

    private object[] DisplayValues(PresetCaptureShortcut row) =>
        [KeyDisplay.DraftBinding(row.Key), row.IntentLabel,
            row.InputPresetId is null ? "★既定を使う" : FindItem(inputs, row.InputPresetId).Name,
            row.LegacyMonitorOutput ? "従来の即時出力" : row.OutputPresetId is null ? "★既定を使う" : FindItem(outputs, row.OutputPresetId).Name];

    private static void SetChoices(ComboBox combo, PresetItem[] choices, string? id, bool mixed)
    {
        combo.Items.Clear();
        combo.Items.Add(FindItem(choices, null));
        combo.Items.AddRange(choices);
        PresetItem selectedItem = mixed ? PresetItem.Mixed : FindItem(choices, id);
        if (!combo.Items.Contains(selectedItem)) combo.Items.Add(selectedItem);
        combo.SelectedItem = selectedItem;
    }

    private static PresetItem FindItem(PresetItem[] choices, string? id) => id is null ? new(null, "既定を使う")
        : choices.FirstOrDefault(p => p.Id == id) ?? new(id, "未登録: " + id);

    private static ComboBox PresetChoice(string name, string label) => new()
    {
        Name = name, AccessibleName = label, Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList
    };

    private sealed record PresetItem(string? Id, string Name)
    {
        internal static readonly PresetItem Mixed = new(null, "混在");
        public override string ToString() => Name;
    }
}

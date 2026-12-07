using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class ExternalApplicationsEditor : UserControl, IScaledLayout
{
    private Action? refreshMetrics;
    void IScaledLayout.RefreshLayoutMetrics() => refreshMetrics?.Invoke();

    private readonly List<ExternalApplication> applications;
    private const int VisibleRows = 6;
    private readonly DataGridView list;
    private readonly TableLayoutPanel root;
    private readonly Button defaultButton, duplicate, delete;
    private readonly TextBox appName;
    private readonly Label pathLabel, argumentLabel;
    private readonly NumericUpDown webDelay;
    private readonly CheckBox webAutoPaste;
    private readonly TextBox webPasteTarget;
    private readonly RowStyle webOptionsRow;
    private readonly Label webOptionsLabel;
    private readonly Panel webOptions;
    private string? installedWebAppId;
    internal TextBox Executable { get; }
    internal TextBox Arguments { get; }
    private readonly Label status = null!;
    private readonly CaptureIntent intent;
    private readonly Func<(IReadOnlyList<CapturePreset> Presets, string NotificationId)> readUsage;
    private readonly ContextMenuStrip newMenu = new();
    private readonly ToolTip argumentTips = new() { AutoPopDelay = 25000, ShowAlways = true };
    internal ExternalApplication[] Applications => applications.ToArray();
    internal string SelectedId { get; private set; } = "";
    private ExternalApplication? EditingApplication => list.SelectedRows.Count == 1
        ? list.SelectedRows[0].Tag as ExternalApplication : null;
    private bool refreshing;
    private readonly Func<ExternalApplication[], string, string?>? saveApplications;
    private ExternalApplicationLaunch launch;
    internal event Action<string>? SelectedChanged;
    internal void SelectApplication(string id)
    {
        UpdateDefaultId(id);
        RefreshUsage();
    }

    private void UpdateDefaultId(string id) => SelectedId = applications.Any(app => app.Id == id) ? id : "";

    internal ExternalApplicationsEditor(CaptureIntent intent, ExternalApplication[] apps, string selectedId, string legacyPath,
        string legacyArgs, IReadOnlyList<EditorPreset> examples, Func<(IReadOnlyList<CapturePreset> Presets, string NotificationId)> readUsage,
        Func<ExternalApplication[], string, string?>? saveApplications = null,
        Func<IReadOnlyList<InstalledWebApp>>? readInstalledWebApps = null)
    {
        string prefix = intent == CaptureIntent.Screenshot ? "Image" : "Video";
        Name = prefix + "ApplicationsEditor"; Dock = DockStyle.Fill;
        this.intent = intent;
        this.readUsage = readUsage;
        this.saveApplications = saveApplications;
        applications = apps.ToList();
        if (apps.Length == 0 && !string.IsNullOrWhiteSpace(legacyPath))
        {
            var legacy = new ExternalApplication { Name = Path.GetFileNameWithoutExtension(legacyPath), Executable = legacyPath, Arguments = legacyArgs };
            applications.Add(legacy); selectedId = legacy.Id;
        }
        root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, SettingsEditorActions.Height));
        for (int row = 0; row < 3; row++) root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        webOptionsRow = new RowStyle(SizeType.Absolute, 0);
        root.RowStyles.Add(webOptionsRow);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, SettingsEditorActions.Height)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        list = new DataGridView
        {
            Name = prefix + "EditorList", Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ScrollBars = ScrollBars.Vertical,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            BackgroundColor = SystemColors.Window
        };
        list.Columns.AddRange(Column("ApplicationName", "アプリ名", 25), Column("Notification", "通知", 18),
            Column("OutputPresets", "出力プリセット", 57));
        root.Controls.Add(list, 0, 0); root.SetColumnSpan(list, 2);
        defaultButton = SettingsEditorActions.CreateDefaultButton(prefix + "EditorDefault", () => Edit(ChangeDefaultApplication));
        defaultButton.Dock = DockStyle.Left;
        defaultButton.Width = 160;
        root.Controls.Add(defaultButton, 0, 1); root.SetColumnSpan(defaultButton, 2);
        UpdateListHeight();
        refreshMetrics = UpdateListHeight;
        FontChanged += (_, _) => UpdateListHeight();
        DpiChangedAfterParent += (_, _) => UpdateListHeight();
        VisibleChanged += (_, _) => { if (Visible) RefreshUsage(); };
        appName = new TextBox { Name = prefix + "EditorName", MaxLength = 80 }; Add("登録名", appName, 2);
        Executable = new TextBox { Name = prefix + "EditorPath", Text = legacyPath }; pathLabel = Add("実行ファイル", Executable, 3);
        Arguments = new TextBox { Name = prefix + "EditorArguments", Text = legacyArgs };
        var argumentInputs = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Arguments.Dock = DockStyle.Top;
        webDelay = new NumericUpDown { Name = prefix + "WebEditorDelaySeconds", Maximum = 60, Width = 100, Visible = false };
        argumentInputs.Controls.Add(Arguments);
        argumentInputs.Controls.Add(webDelay);
        argumentLabel = Add("引数", argumentInputs, 4);
        argumentTips.SetToolTip(webDelay, "画像をクリップボードへコピーしてからURLを開くまでの秒数です。初期値は0秒です。");
        webOptions = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        webAutoPaste = new CheckBox { Name = prefix + "WebAutoPaste", Text = "自動で貼り付ける", AutoSize = true, Dock = DockStyle.Left };
        webPasteTarget = new TextBox { Name = prefix + "WebPasteControlName", AccessibleName = "貼り付け先の入力欄",
            PlaceholderText = "入力欄の名前またはID", MaxLength = 120, Dock = DockStyle.Fill, Enabled = false };
        webOptions.Controls.Add(webPasteTarget);
        webOptions.Controls.Add(webAutoPaste);
        webOptionsLabel = new Label { Text = "貼り付け方法", AutoSize = true, Anchor = AnchorStyles.Left };
        webAutoPaste.CheckedChanged += (_, _) => webPasteTarget.Enabled = webAutoPaste.Checked;
        argumentTips.SetToolTip(webAutoPaste, "登録URLとフォーカスを確認してからCtrl＋Vだけを実行します。チャット等への送信操作は行いません。");
        argumentTips.SetToolTip(webPasteTarget, "現在フォーカスしている入力欄のアクセシビリティ名またはIDを指定します。空欄ではWeb文書そのものにフォーカスがあるときだけ貼り付けます。");
        var newButton = SettingsForm.MakeButton("追加 ▼", prefix + "EditorNew");
        newButton.ContextMenuStrip = newMenu;
        foreach (var preset in examples)
        {
            var item = new ToolStripMenuItem(preset.Name) { Name = preset.Name };
            item.Click += (_, _) =>
            {
                list.ClearSelection();
                SetLaunch(preset.Launch, preset.Executable, preset.Arguments);
                appName.Text = preset.Launch switch
                {
                    ExternalApplicationLaunch.Web => "",
                    ExternalApplicationLaunch.Executable => Path.GetFileNameWithoutExtension(preset.Executable),
                    _ => preset.Name
                };
                status.Text = "新規入力です。［保存］で登録します。";
            };
            newMenu.Items.Add(item);
        }
        if (intent == CaptureIntent.Screenshot)
        {
            var installedMenu = new ToolStripMenuItem("インストール済みPWA") { Name = "InstalledWebApps" };
            installedMenu.DropDownItems.Add("検索中…");
            installedMenu.DropDownOpening += (_, _) =>
            {
                foreach (ToolStripItem entry in installedMenu.DropDownItems.Cast<ToolStripItem>().ToArray())
                {
                    installedMenu.DropDownItems.Remove(entry);
                    entry.Dispose();
                }
                try
                {
                    foreach (var app in (readInstalledWebApps ?? InstalledWebApps.Read)())
                    {
                        var item = new ToolStripMenuItem(app.Name) { ToolTipText = app.Id };
                        item.Click += (_, _) =>
                        {
                            list.ClearSelection();
                            SetLaunch(ExternalApplicationLaunch.InstalledWebApp, "", EditorArguments.Default, pwaId: app.Id);
                            appName.Text = PresetSettings.UniqueName(app.Name, applications.Select(existing => existing.Name));
                            status.Text = "新規入力です。［保存］で登録します。";
                        };
                        installedMenu.DropDownItems.Add(item);
                    }
                    if (installedMenu.DropDownItems.Count == 0)
                        installedMenu.DropDownItems.Add(new ToolStripMenuItem("インストール済みPWAがありません") { Enabled = false });
                }
                catch (IOException ex) { installedMenu.DropDownItems.Add(new ToolStripMenuItem(ex.Message) { Enabled = false }); }
            };
            newMenu.Items.Add(installedMenu);
        }
        newMenu.Opening += (_, _) =>
        {
            for (int i = 0; i < examples.Count; i++)
            {
                var preset = examples[i];
                if (preset.Launch != ExternalApplicationLaunch.SnippingToolPng) continue;
                bool available = PngEditorAssociation.Find(preset.Launch) is not null;
                newMenu.Items[i].Enabled = available;
                newMenu.Items[i].ToolTipText = available ? "" : "このPCにPNGを開く関連付けがありません。";
            }
        };
        newButton.Click += (_, _) => newMenu.Show(newButton, 0, newButton.Height);
        duplicate = SettingsEditorActions.CreateButton("複製", prefix + "EditorDuplicate", () =>
        {
            if (EditingApplication is null) return;
            string name = PresetSettings.UniqueName(appName.Text.Trim() + "のコピー", applications.Select(app => app.Name));
            list.ClearSelection();
            appName.Text = name;
            appName.Select();
        });
        var store = SettingsEditorActions.CreateButton("保存", prefix + "EditorStore", () => Edit(Store), ButtonRole.Primary);
        delete = SettingsEditorActions.CreateButton("削除", prefix + "EditorDelete", () => Edit(Delete), ButtonRole.Danger);
        var buttons = SettingsEditorActions.CreateRow(prefix + "EditorActions", newButton, duplicate, store, delete);
        root.Controls.Add(buttons, 0, 6);
        root.SetColumnSpan(buttons, 2);
        status = new Label { Name = prefix + "EditorStatus", Dock = DockStyle.Fill };
        argumentTips.SetToolTip(Arguments, EditorArguments.Help);
        root.Controls.Add(status, 0, 7); root.SetColumnSpan(status, 2);
        list.SelectionChanged += (_, _) =>
        {
            if (refreshing) return;
            UpdateEditingApplication();
        };
        Refresh(selectedId);
        if (!SelectRow(selectedId)) SelectRow(applications.FirstOrDefault()?.Id);

        static DataGridViewTextBoxColumn Column(string name, string heading, float fillWeight) =>
            new() { Name = name, HeaderText = heading, FillWeight = fillWeight, SortMode = DataGridViewColumnSortMode.NotSortable };

        void UpdateListHeight()
        {
            int rowHeight = Font.Height + UiScale.Logical(this, 8);
            list.RowTemplate.Height = rowHeight;
            foreach (DataGridViewRow row in list.Rows) row.Height = rowHeight;
            list.ColumnHeadersHeight = rowHeight;
            root.RowStyles[0].Height = list.ColumnHeadersHeight + VisibleRows * rowHeight
                + list.Margin.Vertical + UiScale.Logical(this, 2);
        }

        Label Add(string label, Control control, int row)
        {
            var caption = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            root.Controls.Add(caption, 0, row);
            control.Dock = DockStyle.Fill; root.Controls.Add(control, 1, row);
            return caption;
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            newMenu.Dispose();
            argumentTips.Dispose();
            if (webOptions.Parent is null) webOptions.Dispose();
            if (webOptionsLabel.Parent is null) webOptionsLabel.Dispose();
        }
        base.Dispose(disposing);
    }
    internal void LoadRestoredApplications(ExternalApplication[] restored, string selectedId)
    {
        string? editingId = EditingApplication?.Id;
        applications.Clear();
        applications.AddRange(restored);
        Refresh(selectedId, notifySelection: false);
        if (!SelectRow(editingId))
        {
            appName.Clear();
            SetLaunch(ExternalApplicationLaunch.Executable, "", "");
        }
        status.Text = "";
    }
    private void Refresh(string id, bool notifySelection = true)
    {
        refreshing = true;
        try
        {
            list.Rows.Clear();
            foreach (var app in applications)
                list.Rows[list.Rows.Add(app.Name, "", "")].Tag = app;
            list.CurrentCell = null;
            list.ClearSelection();
            UpdateDefaultId(id);
        }
        finally { refreshing = false; }
        if (notifySelection) SelectedChanged?.Invoke(SelectedId);
        RefreshUsage();
    }

    private string? EditorId(CapturePreset preset) => intent == CaptureIntent.Screenshot ? preset.ImageEditorId : preset.VideoEditorId;

    internal void RefreshUsage()
    {
        var (presets, notificationId) = readUsage();
        bool notificationHasDirectApp = applications.Any(app => app.Id == notificationId);
        foreach (DataGridViewRow row in list.Rows)
        {
            var app = (ExternalApplication)row.Tag!;
            var linked = presets.Where(preset => EditorId(preset) == app.Id).ToArray();
            row.Cells[0].Value = app.Id == SelectedId ? "★ " + app.Name : app.Name;
            row.Cells[1].Value = app.Id == notificationId ? "通知用に指定"
                : !notificationHasDirectApp && linked.Length > 0 ? "出力プリセットのアプリを使う" : "—";
            row.Cells[2].Value = linked.Length == 0 ? "—" : string.Join("、", linked.Select(DisplayName));
            row.Cells[2].ToolTipText = string.Join("\n", linked.Select(preset => DisplayName(preset)
                + (preset.Destination.HasFlag(OutputDestination.ExternalApp) ? "" : "（自動で開く：OFF）")));
        }
        UpdateSelectionActions(EditingApplication);

        static string DisplayName(CapturePreset preset) => (preset.IsDefault ? "★ " : "") + preset.Name;
    }

    private void ChangeDefaultApplication()
    {
        if (EditingApplication is not { } app) return;
        string id = app.Id == SelectedId ? "" : app.Id;
        if (saveApplications?.Invoke(Applications, id) is { } error) throw new ArgumentException(error);
        SelectedId = id;
        SelectedChanged?.Invoke(SelectedId);
        RefreshUsage();
        status.Text = id.Length == 0 ? "外部アプリの既定を解除しました。" : "外部アプリの既定を保存しました。";
    }

    private void UpdateEditingApplication()
    {
        var app = EditingApplication;
        UpdateSelectionActions(app);
        if (app is null) return;
        appName.Text = app.Name;
        SetLaunch(app.Launch, app.WebUrl ?? app.Executable, app.Arguments, app.WebDelaySeconds,
            app.WebAutoPaste, app.WebPasteControlName, app.InstalledWebAppId);
    }

    private void UpdateSelectionActions(ExternalApplication? app)
    {
        defaultButton.Enabled = duplicate.Enabled = delete.Enabled = app is not null;
        defaultButton.Text = app?.Id == SelectedId ? "既定を解除" : SettingsEditorActions.MakeDefaultText;
    }

    private bool SelectRow(string? id)
    {
        int index = applications.FindIndex(app => app.Id == id);
        if (index < 0) return false;
        refreshing = true;
        try
        {
            list.ClearSelection();
            var row = list.Rows[index];
            list.CurrentCell = row.Cells[0];
            row.Selected = true;
        }
        finally { refreshing = false; }
        UpdateEditingApplication();
        return true;
    }
    private void SetLaunch(ExternalApplicationLaunch kind, string path, string arguments, int delaySeconds = 0,
        bool autoPaste = false, string? pasteTarget = null, string? pwaId = null)
    {
        launch = kind;
        installedWebAppId = pwaId;
        bool web = kind is ExternalApplicationLaunch.Web or ExternalApplicationLaunch.InstalledWebApp;
        Executable.Text = path; Arguments.Text = arguments;
        Executable.ReadOnly = kind == ExternalApplicationLaunch.SnippingToolPng;
        Arguments.ReadOnly = kind != ExternalApplicationLaunch.Executable;
        Executable.PlaceholderText = Executable.ReadOnly ? "WindowsのPNG関連付け" : "";
        pathLabel.Text = pwaId is not null ? "貼り付け先URL" : web ? "URL" : "実行ファイル";
        argumentLabel.Text = web ? "起動待ち時間（秒）" : "引数";
        Arguments.Visible = !web;
        webDelay.Visible = web;
        webDelay.Value = delaySeconds;
        webOptionsRow.Height = web ? 38 : 0;
        if (web && webOptions.Parent is null)
        {
            root.Controls.Add(webOptionsLabel, 0, 5);
            root.Controls.Add(webOptions, 1, 5);
        }
        else if (!web && webOptions.Parent is not null)
        {
            root.Controls.Remove(webOptionsLabel);
            root.Controls.Remove(webOptions);
        }
        webAutoPaste.Checked = autoPaste;
        webPasteTarget.Text = pasteTarget ?? "";
        argumentTips.SetToolTip(Executable, pwaId is not null ? "自動貼り付け時に照合する、PWA内の正確なページURLです。手動貼り付けでは空欄でも起動できます。" :
            web ? "画像コピー後にブラウザーで開くURLです。" : "");
    }
    private void Edit(Action update)
    {
        try { update(); }
        catch (ArgumentException ex) { status.Text = ex.Message; }
    }

    private void Store()
    {
        var prior = EditingApplication;
        bool web = launch is ExternalApplicationLaunch.Web or ExternalApplicationLaunch.InstalledWebApp;
        var app = new ExternalApplication { Id = prior?.Id ?? Guid.NewGuid().ToString("N"), Name = appName.Text.Trim(), BuiltInKey = prior?.BuiltInKey,
            Launch = launch, Executable = web ? "" : Environment.ExpandEnvironmentVariables(Executable.Text.Trim().Trim('"')),
            Arguments = web ? EditorArguments.Default : Arguments.Text, WebUrl = web && Executable.Text.Trim() is { Length: > 0 } url ? url : null,
            WebDelaySeconds = web ? (int)webDelay.Value : 0, WebAutoPaste = web && webAutoPaste.Checked,
            WebPasteControlName = web && webPasteTarget.Text.Trim() is { Length: > 0 } target ? target : null,
            InstalledWebAppId = installedWebAppId };
        var next = applications.ToList();
        int index = next.FindIndex(candidate => candidate.Id == app.Id);
        if (index < 0) next.Add(app);
        else next[index] = app;
        ApplyApplications(next.ToArray(), SelectedId, app.Id);
    }

    private void Delete()
    {
        if (EditingApplication is not { } app) return;
        var (presets, notificationId) = readUsage();
        if (SelectedId == app.Id || notificationId == app.Id || presets.Any(preset => EditorId(preset) == app.Id))
            throw new ArgumentException("通知または出力プリセットで参照中です。先に指定を変更してください。");
        ExternalApplication[] next = applications.Where(candidate => candidate.Id != app.Id).ToArray();
        int index = list.SelectedRows[0].Index;
        ApplyApplications(next, SelectedId, next.Length == 0 ? null : next[Math.Min(index, next.Length - 1)].Id);
        if (next.Length == 0)
        {
            appName.Clear();
            SetLaunch(ExternalApplicationLaunch.Executable, "", EditorArguments.Default);
        }
    }
    private void ApplyApplications(ExternalApplication[] next, string selectedId, string? editingId)
    {
        ExternalApplication.ValidateList(next, selectedId);
        if (saveApplications?.Invoke(next, selectedId) is { } error) throw new ArgumentException(error);
        applications.Clear();
        applications.AddRange(next);
        Refresh(selectedId);
        if (editingId is not null) SelectRow(editingId);
        status.Text = saveApplications is null ? "一覧を更新しました。" : "外部アプリの設定を保存しました。";
    }
}

using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class RemoteHotkeyForm : BrandedForm
{
    internal const string SettingsTitle = "リモート接続のキー設定";
    private readonly CheckBox passHotkeys = new()
    {
        Name = "PassHotkeysToRemoteApps", Text = "登録したリモート接続アプリに撮影キーを渡す",
        AutoSize = true, Anchor = AnchorStyles.Left
    };
    private readonly TextBox applications = new()
    {
        Name = "RemoteHotkeyApplicationNames", AccessibleName = "対象アプリの実行ファイル名",
        MaxLength = RemoteHotkeyPassthrough.MaximumApplications * (RemoteHotkeyPassthrough.MaximumNameLength + 2),
        Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill
    };

    internal RemoteHotkeyForm(AppSettings current, Func<bool, string[], string?> save) : base(SettingsTitle)
    {
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(550, 340);
        MinimumSize = Size;
        ShowInTaskbar = false;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        layout.RowStyles.Add(new(SizeType.Absolute, SettingsEditorActions.Height));
        var nameLabel = new Label { Text = "対象アプリ（1行に1件）", AutoSize = true, Anchor = AnchorStyles.Left };
        var error = new Label { Name = "RemoteHotkeyError", ForeColor = Color.DarkRed, Dock = DockStyle.Fill };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Margin = Padding.Empty };
        var cancel = SettingsForm.MakeButton("キャンセル", "CancelRemoteHotkeySettings", ButtonRole.Neutral);
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Width = 112;
        var apply = SettingsEditorActions.CreateButton("適用", "ApplyRemoteHotkeySettings", Apply, ButtonRole.Primary);
        var reset = SettingsEditorActions.CreateButton("初期設定に戻す", "ResetRemoteHotkeySettings", () => Load(new AppSettings()));
        reset.Width = 168;
        actions.Controls.AddRange([cancel, apply, reset]);
        layout.Controls.Add(passHotkeys, 0, 0);
        layout.Controls.Add(nameLabel, 0, 1);
        layout.Controls.Add(applications, 0, 2);
        layout.Controls.Add(error, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);
        AcceptButton = apply;
        CancelButton = cancel;
        var tips = new ToolTip();
        Disposed += (_, _) => tips.Dispose();
        tips.SetToolTip(passHotkeys, "登録したアプリが前面のとき、SSCaptureの撮影ショートカットをアプリへ渡します。接続先への転送は、そのアプリの設定に従います。");
        tips.SetToolTip(applications, "タスク マネージャーの「詳細」に表示される、.exeを含む名前を1行に1件入力します。最大128件です。");
        tips.SetToolTip(nameLabel, tips.GetToolTip(applications));
        passHotkeys.CheckedChanged += (_, _) => RefreshDraft();
        applications.TextChanged += (_, _) => RefreshDraft();
        Load(current);
        return;

        void Load(AppSettings settings)
        {
            passHotkeys.Checked = settings.PassHotkeysToRemoteApps;
            applications.Lines = settings.RemoteHotkeyApplicationNames;
            RefreshDraft();
        }

        void RefreshDraft()
        {
            error.Text = "";
            apply.Enabled = passHotkeys.Checked != current.PassHotkeysToRemoteApps ||
                !applications.Lines.SequenceEqual(current.RemoteHotkeyApplicationNames);
        }

        void Apply()
        {
            try
            {
                string[] names = RemoteHotkeyPassthrough.ReadApplications(applications.Lines);
                bool changed = passHotkeys.Checked != current.PassHotkeysToRemoteApps ||
                    !names.SequenceEqual(current.RemoteHotkeyApplicationNames);
                error.Text = changed ? save(passHotkeys.Checked, names) ?? "" : "";
                if (error.Text.Length == 0) DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        }
    }
}

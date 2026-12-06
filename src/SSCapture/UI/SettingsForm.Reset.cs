using SSCapture.Services;

namespace SSCapture.UI;

internal sealed partial class SettingsForm
{
    private bool resettingAll;
    private SavedRegion[] shortcutResetInputs = [];
    private CapturePreset? shortcutResetOutput;

    internal async Task ResetAllAsync(Func<bool>? confirm = null)
    {
        if (resetAllSettings is null || resettingAll || IsDisposed) return;
        if (startupSettings.IsWorking)
        {
            SetStatus("自動起動の確認または更新が終わってから初期化してください。", true);
            return;
        }
        bool accepted;
        if (confirm is not null) accepted = confirm();
        else
        {
            using var dialog = new PresetResetConfirmation("全設定");
            accepted = dialog.ShowDialog(this) == DialogResult.OK;
        }
        if (!accepted) return;

        resettingAll = true;
        Enabled = false;
        try
        {
            if (await resetAllSettings() is { } error && !IsDisposed) SetStatus(error, true);
        }
        finally
        {
            resettingAll = false;
            if (!IsDisposed) Enabled = true;
        }
    }

    private void AddPageActions(TabPage page)
    {
        var actions = new FlowLayoutPanel { Name = "PageResetActions", Dock = DockStyle.Bottom,
            Height = SettingsEditorActions.Height, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        var reset = MakeButton("初期設定に戻す", "ResetSettingsPage");
        reset.Width = 168;
        reset.Margin = new Padding(0, 4, 3, 4);
        reset.CausesValidation = false;
        reset.Click += (_, _) => ResetSelectedPage();
        actions.Controls.Add(reset);
        if (PageDraft(page) is { } readDraft)
            AddApplyButton(actions, page, readDraft, () => RestorePageDraft(page), isBasic: page.Text == "基本");
        else if (page == workShortcutPage)
        {
            var revert = AddRevertButton(actions, () =>
            {
                shortcutResetInputs = [];
                shortcutResetOutput = null;
                RefreshPresetShortcutChoices();
                presetShortcutEditor.LoadRows(committed.PresetCaptureShortcuts ?? []);
                lastRecipeKey.Value = committed.LastRecipeShortcut;
            });
            void Refresh()
            {
                var candidate = ReadWorkingShortcuts();
                bool changed = candidate.LastRecipeShortcut != committed.LastRecipeShortcut ||
                    !candidate.PresetCaptureShortcuts!.SequenceEqual(committed.PresetCaptureShortcuts ?? []);
                revert.Enabled = changed;
                presetShortcutEditor.SetValidation(changed, changed ? WorkingShortcutError(candidate) : null);
            }
            presetShortcutEditor.DraftChanged += (_, _) => Refresh();
            lastRecipeKey.ValueChanged += (_, _) => Refresh();
            refreshSettingControls += Refresh;
            Refresh();

            var footer = new Panel { Name = "WorkShortcutFooter", Dock = DockStyle.Bottom, Height = actions.Height };
            actions.AutoSize = true;
            actions.Dock = DockStyle.Right;
            var tools = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var conflict = CreateConflictToolsButton(page);
            conflict.Margin = new Padding(0, 4, 8, 4);
            var remote = SettingsEditorActions.CreateButton(RemoteHotkeyForm.SettingsTitle, "OpenRemoteHotkeySettings", OpenRemoteHotkeySettings);
            remote.Width = 184;
            remote.Margin = new Padding(0, 4, 0, 4);
            tools.Controls.AddRange([conflict, remote]);
            footer.Controls.AddRange([tools, actions]);
            page.Controls.Add(footer);
            return;
        }
        page.Controls.Add(actions);
    }

    private void OpenRemoteHotkeySettings()
    {
        using var dialog = new RemoteHotkeyForm(committed, (enabled, names) => CommitEditorSettings(committed with
        {
            PassHotkeysToRemoteApps = enabled,
            RemoteHotkeyApplicationNames = names
        }));
        if (dialog.ShowDialog(this) == DialogResult.OK) SetStatus("リモート接続のキー設定を適用しました。");
    }

    internal void ResetSelectedPage(Func<bool>? confirm = null)
    {
        var defaults = new AppSettings();
        try
        {
            switch (SelectedCategory)
            {
                case "入力プリセット":
                    if (ConfirmPresetReset())
                    {
                        var next = StandardRegistrationReset.RestoreInputs(committed);
                        CompletePresetReset(CommitInputs(next.SavedRegions), () => inputPresetEditor.LoadRestoredRegions(committed.SavedRegions));
                    }
                    return;
                case "出力プリセット":
                    if (ConfirmPresetReset())
                    {
                        var next = StandardRegistrationReset.RestoreOutputs(committed) with { OneOcrDirectory = defaults.OneOcrDirectory };
                        CompletePresetReset(CommitEditorSettings(next), () =>
                        {
                            presetEditor.LoadPresets(committed.CapturePresets, committed.CapturePresets.Single(preset => preset.IsDefault).Id);
                            oneOcrDirectory.Text = defaults.OneOcrDirectory;
                        });
                    }
                    return;
                case "基本":
                    LoadBasicDraft(defaults);
                    startupSettings.ResetDraft();
                    break;
                case "通知":
                    LoadNotificationDraft(defaults);
                    break;
                case "履歴":
                    keepHistory.Checked = defaults.KeepHistory;
                    historyRetentionDays.Value = defaults.HistoryRetentionDays;
                    persistHistory.Checked = defaults.PersistHistory;
                    break;
                case "外部アプリ":
                    if (ConfirmPresetReset())
                    {
                        var restored = StandardRegistrationReset.RestoreExternalApplications(committed);
                        if (CommitEditorSettings(restored) is { } error) { SetStatus(error, true); return; }
                        imageApps.LoadRestoredApplications(committed.ImageEditors, committed.SelectedImageEditorId);
                        videoApps.LoadRestoredApplications(committed.VideoEditors, committed.SelectedVideoEditorId);
                        presetEditor.RefreshApplications();
                        imageApps.RefreshUsage();
                        videoApps.RefreshUsage();
                        SetStatus("標準の外部アプリを初期設定に戻しました。");
                    }
                    return;
                case "ショートカット":
                    ResetShortcutDraft(defaults);
                    break;
                case "コマンド生成":
                    captureCommand.ResetDraft();
                    SetStatus("コマンド生成の入力を初期値に戻しました。");
                    return;
                default:
                    return;
            }
            refreshSettingControls?.Invoke();
            string button = SelectedCategory == "ショートカット" && shortcutTabs.SelectedTab == workShortcutPage ? "保存" : "適用";
            SetStatus($"初期値を設定しました。{button}で確定します。");
        }
        catch (ArgumentException ex)
        {
            SetStatus("初期設定に戻せませんでした。 " + ex.Message, true);
        }

        bool ConfirmPresetReset()
        {
            if (confirm is not null) return confirm();
            using var dialog = new PresetResetConfirmation(SelectedCategory!);
            return dialog.ShowDialog(this) == DialogResult.OK;
        }
    }

    private void CompletePresetReset(string? error, Action reload)
    {
        if (error is not null) { SetStatus(error, true); return; }
        reload();
        RefreshPresetShortcutChoices();
        SetStatus("標準プリセットを初期設定に戻しました。");
    }

    private void RestorePageDraft(TabPage page)
    {
        switch (page.Text)
        {
            case "基本":
                LoadBasicDraft(committed);
                startupSettings.RevertDraft();
                break;
            case "通知":
                LoadNotificationDraft(committed);
                break;
            case "履歴":
                keepHistory.Checked = committed.KeepHistory;
                historyRetentionDays.Value = committed.HistoryRetentionDays;
                persistHistory.Checked = committed.PersistHistory;
                break;
            case FirstPointTab:
                captureBeforeKeys.ResetDraft(committed.CaptureBeforeKeys, committed.CaptureMouse);
                break;
            case SecondPointTab:
                captureKeys.ResetDraft(committed.CaptureKeys, committed.CaptureMouse);
                break;
        }
    }

    private void LoadNotificationDraft(AppSettings settings)
    {
        notificationDisplay.SelectedIndex = (int)settings.NotificationDisplay;
        notificationCorner.SelectedIndex = (int)settings.NotificationCorner;
        notificationDuration.Value = settings.NotificationDurationSeconds;
        holdNotification.Checked = settings.HoldNotificationWhileApproaching;
        playCaptureSound.Checked = settings.PlayCaptureSound;
        notificationApplication.SelectedIndex = Enumerable.Range(0, notificationApplication.Items.Count)
            .FirstOrDefault(index => ((NotificationAppItem)notificationApplication.Items[index]!).Id == settings.NotificationApplicationId);
    }

    private void LoadBasicDraft(AppSettings defaults)
    {
        limitToStartingMonitor.Checked = defaults.LimitToStartingMonitor;
        dimCaptureBackground.Checked = defaults.DimCaptureBackground;
        shareCapturePresentation.Checked = defaults.ShareCapturePresentation;
        gridEnabled.Checked = defaults.Grid20;
        gridStep.Value = defaults.GridStepPixels;
        snapDistance.Value = defaults.SnapDistancePixels;
        guideEnabled.Checked = defaults.ShowSelectionGuide;
        guideDisplay.SelectedIndex = (int)defaults.SelectionGuideDisplay;
        pointerGuideEnabled.Checked = defaults.ShowPointerGuide;
        crosshairGuideEnabled.Checked = defaults.ShowCrosshairGuide;
        magnifierEnabled.Checked = defaults.ShowMagnifier;
        magnifierDotCount.SelectedItem = defaults.MagnifierDotCount;
        magnifierZoom.Value = defaults.MagnifierZoom;
        runAsAdministrator.Checked = defaults.RunAsAdministrator;
    }

    private void ResetShortcutDraft(AppSettings defaults)
    {
        switch (shortcutTabs.SelectedTab?.Text)
        {
            case "PC作業中":
                var rows = PresetCaptureShortcut.Migrate(defaults).PresetCaptureShortcuts!;
                var resetBase = committed with { LastRecipeShortcut = defaults.LastRecipeShortcut };
                var fixedShortcut = PresetCaptureShortcut.FindDefaultFixedAssignment(resetBase with { PresetCaptureShortcuts = rows });
                if (fixedShortcut is not null) rows = [.. rows, fixedShortcut];
                rows = PresetSettings.WithOcrShortcuts(resetBase, rows);
                var monitors = listMonitors();
                var withPresets = PresetSettings.AddMissingMonitorShortcutPresets(resetBase, monitors);
                rows = PresetSettings.WithMonitorShortcuts(withPresets, rows, monitors);
                (withPresets with { PresetCaptureShortcuts = rows }).Validate();
                shortcutResetInputs = withPresets.SavedRegions.ExceptBy(committed.SavedRegions.Select(preset => preset.Id), preset => preset.Id).ToArray();
                shortcutResetOutput = withPresets.CapturePresets.ExceptBy(committed.CapturePresets.Select(preset => preset.Id), preset => preset.Id).SingleOrDefault();
                RefreshPresetShortcutChoices();
                presetShortcutEditor.LoadRows(rows);
                lastRecipeKey.Value = defaults.LastRecipeShortcut;
                break;
            case FirstPointTab:
                captureBeforeKeys.ResetDraft(defaults.CaptureBeforeKeys, defaults.CaptureMouse);
                break;
            case SecondPointTab:
                captureKeys.ResetDraft(defaults.CaptureKeys, defaults.CaptureMouse);
                break;
        }
    }

    private sealed class PresetResetConfirmation : BrandedForm
    {
        internal PresetResetConfirmation(string category) : base("初期設定に戻す")
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;

            var content = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16) };
            content.Controls.Add(new Label { AutoSize = true, Text = category switch
            {
                "全設定" => "自作プリセット、登録した外部アプリ、キー割り当てを含め、すべての設定を初期化して再起動します。\n"
                    + "SSCapture単体の自動起動をOFFにします。KotorinToys経由の自動起動、撮影ファイル、保存済み履歴は保持します。",
                "外部アプリ" => "標準の外部アプリを初期値に戻して保存します。\n利用者が追加したアプリと既定の指定は保持します。",
                _ => $"「{category}」の標準プリセットを初期値に戻して保存します。\n自作プリセットは保持します。"
            } });
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, WrapContents = false };
            var cancel = MakeButton("キャンセル", "CancelResetSettingsPage", ButtonRole.Neutral);
            cancel.Width = 120;
            cancel.DialogResult = DialogResult.Cancel;
            var reset = MakeButton(category == "全設定" ? "初期化して再起動" : "初期設定に戻す", "ConfirmResetSettingsPage",
                category == "全設定" ? ButtonRole.Danger : ButtonRole.Primary);
            reset.Width = 168;
            reset.DialogResult = DialogResult.OK;
            buttons.Controls.AddRange([reset, cancel]);
            content.Controls.Add(buttons);
            Controls.Add(content);
            AcceptButton = CancelButton = cancel;
        }
    }
}

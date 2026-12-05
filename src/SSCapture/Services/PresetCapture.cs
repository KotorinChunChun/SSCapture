namespace SSCapture.Services;

internal sealed record PresetCaptureShortcut(string Key, string? InputPresetId = null, string? OutputPresetId = null,
    bool LegacyInstantOutput = false, CaptureIntent Intent = CaptureIntent.Screenshot)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectRangeWithDefaultInput { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacyMonitorOutput { get; init; }

    internal string IntentLabel => Intent == CaptureIntent.Recording ? "録画" : "静止画";
    internal string Label(int index) => $"{IntentLabel}の割り当て {index + 1}（{KeyDisplay.DraftBinding(Key)}）";
    internal bool UsesNormalSelection => Intent == CaptureIntent.Screenshot && InputPresetId is null && SelectRangeWithDefaultInput;
    internal bool UsesDirectCapture(SavedRegion input) =>
        Intent == CaptureIntent.Screenshot && !UsesNormalSelection && input.UseFixedCoordinates;

    internal static (string Label, string Key, CaptureIntent Intent)[] LegacySlots(AppSettings settings) =>
    [
        ("静止画のキー1", settings.ScreenshotShortcut1, CaptureIntent.Screenshot),
        ("静止画のキー2", settings.ScreenshotShortcut2, CaptureIntent.Screenshot),
        ("録画のキー1", settings.RecordingShortcut1, CaptureIntent.Recording),
        ("録画のキー2", settings.RecordingShortcut2, CaptureIntent.Recording)
    ];

    internal static AppSettings Migrate(AppSettings settings)
    {
        var rows = settings.PresetCaptureShortcuts ?? settings.SavedRegions
            .Where(region => !string.IsNullOrWhiteSpace(region.Shortcut))
            .Select(region => new PresetCaptureShortcut(region.Shortcut, region.Id, LegacyInstantOutput: region.UseFixedCoordinates))
            .ToArray();
        var legacySlots = LegacySlots(settings);
        // 旧通常キーは既定入力が登録座標でも選択画面を開いていた。
        var normalized = rows.Concat(legacySlots.Where(slot => !string.IsNullOrWhiteSpace(slot.Key))
            .Select(slot => new PresetCaptureShortcut(slot.Key, Intent: slot.Intent)
            {
                SelectRangeWithDefaultInput = slot.Intent == CaptureIntent.Screenshot
            })).Select(Normalize).ToArray();
        bool hasLegacyRegionKeys = settings.SavedRegions.Any(region => !string.IsNullOrEmpty(region.Shortcut));
        if (settings.PresetCaptureShortcuts is not null && !hasLegacyRegionKeys &&
            legacySlots.All(slot => slot.Key == "") && rows.SequenceEqual(normalized)) return settings;
        return settings with
        {
            PresetCaptureShortcuts = normalized,
            ScreenshotShortcut1 = "", ScreenshotShortcut2 = "",
            RecordingShortcut1 = "", RecordingShortcut2 = "",
            SavedRegions = hasLegacyRegionKeys ? settings.SavedRegions.Select(region => string.IsNullOrEmpty(region.Shortcut)
                ? region : region with { Shortcut = "" }).ToArray() : settings.SavedRegions
        };
    }

    internal static PresetCaptureShortcut? FindDefaultFixedAssignment(AppSettings settings)
    {
        const string key = "Win+Shift+Q";
        if (settings.SavedRegions.FirstOrDefault(region => region.BuiltInKey == PresetSettings.DefaultFixedShortcutPresetKey) is not { } preset)
            return null;
        var used = (settings.PresetCaptureShortcuts ?? []).Select(row => row.Key)
            .Concat(settings.InstantShortcuts).Append(settings.LastRecipeShortcut);
        return used.Any(value => HotkeyBinding.Parse(value) == HotkeyBinding.Parse(key)) ? null : new(key, preset.Id);
    }

    internal static AppSettings MigrateMonitorShortcuts(AppSettings settings)
    {
        if (settings.InstantShortcuts is not { Length: 10 })
            throw new ArgumentException("即時撮影のショートカットはディスプレイ1～10の10件を指定してください。");
        if (settings.InstantShortcuts.All(string.IsNullOrWhiteSpace)) return settings;
        var inputs = settings.SavedRegions.ToList();
        var rows = settings.PresetCaptureShortcuts!.ToList();
        for (int index = 0; index < settings.InstantShortcuts.Length; index++)
        {
            if (HotkeyBinding.Parse(settings.InstantShortcuts[index]) is not { } key) continue;
            var template = PresetSettings.MonitorInput(index + 1);
            var input = inputs.FirstOrDefault(region => region.Mode == CaptureMode.Monitor &&
                region.BuiltInKey == template.BuiltInKey && region.Monitor == template.Monitor);
            if (input is null)
            {
                input = template with
                {
                    Id = PresetSettings.UniqueId(template.Id, inputs.Select(region => region.Id)),
                    Name = PresetSettings.UniqueName(template.Name, inputs.Select(region => region.Name)),
                    BuiltInKey = inputs.Any(region => region.BuiltInKey == template.BuiltInKey) ? null : template.BuiltInKey
                };
                inputs.Add(input);
            }
            rows.Add(new(key.ToString(), input.Id) { LegacyMonitorOutput = true });
        }
        return settings with
        {
            SavedRegions = inputs.ToArray(), PresetCaptureShortcuts = rows.ToArray(),
            InstantShortcuts = Enumerable.Repeat("", 10).ToArray()
        };
    }

    private static PresetCaptureShortcut Normalize(PresetCaptureShortcut row, int index)
    {
        try
        {
            if (HotkeyBinding.Parse(row?.Key) is not { } key)
                throw new ArgumentException("ショートカットキーを指定してください。");
            return row! with
            {
                Key = key.ToString(),
                LegacyInstantOutput = row.Intent == CaptureIntent.Screenshot &&
                    !row.UsesNormalSelection && row.OutputPresetId is null && row.LegacyInstantOutput,
                LegacyMonitorOutput = row.Intent == CaptureIntent.Screenshot && row.InputPresetId is not null &&
                    row.OutputPresetId is null && row.LegacyMonitorOutput
            };
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException($"プリセット撮影 {index + 1}: {ex.Message}", ex);
        }
    }

    internal int? LegacyMonitorNumber(SavedRegion input) =>
        LegacyMonitorOutput && Intent == CaptureIntent.Screenshot && OutputPresetId is null &&
        input.Mode == CaptureMode.Monitor && input.Monitor is { Number: >= 1 and <= 10, HardwareId: null }
            ? input.Monitor.Number : null;

    internal static string? ReferenceError(PresetCaptureShortcut[] rows, string id, bool input)
    {
        int[] indices = Enumerable.Range(0, rows.Length)
            .Where(index => id == (input ? rows[index].InputPresetId : rows[index].OutputPresetId)).ToArray();
        if (indices.Length == 0) return null;
        string referencedBy = string.Join("、", indices.Select(index => rows[index].Label(index)));
        return $"{referencedBy}で使用中です。ショートカットの割り当てを変更または削除し、保存してください。";
    }
}

internal sealed record ResolvedPresetCapture(SavedRegion Input, CapturePreset Output, AppSettings Settings, bool LegacyInstantOutput)
{
    internal static ResolvedPresetCapture Resolve(AppSettings settings, string? inputId, string? outputId,
        bool legacyInstantOutput = false)
    {
        settings = settings.EnsurePresets();
        SavedRegion input = inputId is null ? settings.SavedRegions.Single(p => p.IsDefault)
            : settings.SavedRegions.SingleOrDefault(p => p.Id == inputId)
                ?? throw new ArgumentException("入力プリセットが見つかりません: " + inputId);
        CapturePreset output = outputId is null ? settings.CapturePresets.Single(p => p.IsDefault)
            : settings.CapturePresets.SingleOrDefault(p => p.Id == outputId)
                ?? throw new ArgumentException("出力プリセットが見つかりません: " + outputId);
        return new(input, output, ApplySettings(settings, input, output),
            legacyInstantOutput && input.UseFixedCoordinates && outputId is null);
    }

    internal static AppSettings ApplySettings(AppSettings settings, SavedRegion input, CapturePreset output) =>
        output.Apply(input.Apply(settings)).ResolveEditors() with
        {
            CaptureInputPreset = new(input.Id, input.Name), CaptureOutputPreset = new(output.Id, output.Name)
        };
}

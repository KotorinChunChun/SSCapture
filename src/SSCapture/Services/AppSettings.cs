namespace SSCapture.Services;

internal sealed record AppSettings
{
    public string SaveDirectory { get; init; } = DefaultSaveDirectory();
    public bool OpenFolderAfterSave { get; init; }
    public string FileNamePattern { get; init; } = Services.FileNamePattern.Default;
    public string OcrSeparator { get; init; } = "_";
    public string OneOcrDirectory { get; init; } = "";
    public CaptureMode DefaultMode { get; init; } = CaptureMode.Rectangle;
    public int SchemaVersion { get; init; } = 3;
    public int PresetSchemaVersion { get; init; }
    public int ExternalApplicationsVersion { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasShortcuts => HotkeyBinding.ReadAssignments(this).Length > 0;
    public string ScreenshotShortcut1 { get; init; } = "Win+Shift+S";
    public string ScreenshotShortcut2 { get; init; } = "";
    public string RecordingShortcut1 { get; init; } = "Win+Shift+R";
    public string RecordingShortcut2 { get; init; } = "";
    public string[] InstantShortcuts { get; init; } = Enumerable.Repeat("", 10).ToArray();
    internal const string LastRegionKeyId = "$last";
    internal const string LastRecipeKeyId = "$last-recipe";
    internal const string DefaultLastRecipeShortcut = "Win+Ctrl+Shift+S";
    public string LastRecipeShortcut { get; init; } = DefaultLastRecipeShortcut;
    public bool PassHotkeysToRemoteApps { get; init; }
    public string[] RemoteHotkeyApplicationNames { get; init; } = ["mstsc.exe"];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PresetCaptureShortcut[]? PresetCaptureShortcuts { get; init; }
    public SavedRegion[] SavedRegions { get; init; } = [];
    public CapturePreset[] CapturePresets { get; init; } = [];
    public int FixedWidth { get; init; } = PresetSettings.InitialFixedWidth;
    public int FixedHeight { get; init; } = PresetSettings.InitialFixedHeight;
    public CaptureAnchor FixedCaptureAnchor { get; init; } = CaptureAnchor.TopLeft;
    public bool IncludeCursor { get; init; }
    public Capture.CaptureSelectionMethod SelectionMethod { get; init; }
    public bool KeepHistory { get; init; }
    public int HistoryRetentionDays { get; init; }
    public bool PersistHistory { get; init; }
    public bool RunAsAdministrator { get; init; }
    public NotificationDisplay NotificationDisplay { get; init; } = Services.NotificationDisplay.Main;
    public int NotificationDurationSeconds { get; init; } = 1;
    public bool HoldNotificationWhileApproaching { get; init; } = true;
    public NotificationClickAction NotificationClickAction { get; init; } = Services.NotificationClickAction.OpenFolder;
    public string NotificationApplicationId { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowCaptureNotification => NotificationDurationSeconds > 0;
    public bool PlayCaptureSound { get; init; } = true;
    public NotificationCorner NotificationCorner { get; init; } = Services.NotificationCorner.BottomRight;
    public bool FreezeFrame { get; init; } = true;
    public bool DimCaptureBackground { get; init; } = true;
    public CaptureMetadataMode MetadataMode { get; init; }
    public bool LimitToStartingMonitor { get; init; } = true;
    public int ScreenshotPaddingPixels { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ScreenshotPaddingColorArgb { get; init; }
    public ScreenshotColorDepth ScreenshotColorDepth { get; init; }
    public WindowCrop WindowCrop { get; init; }
    public bool Grid20 { get; init; }
    public int SnapDistancePixels { get; init; } = Capture.SelectionSnap.Distance;
    internal const int DefaultGridStepPixels = 20;
    public int GridStepPixels { get; init; } = DefaultGridStepPixels;
    public Capture.CaptureKeyMap CaptureKeys { get; init; } = Capture.CaptureKeyDefaults.Current.Drag;
    public Capture.CaptureKeyMap CaptureBeforeKeys { get; init; } = Capture.CaptureKeyMap.BeforeDefaults;
    public Capture.CaptureActivation ControlActivation { get; init; } = Capture.CaptureKeyDefaults.Current.ControlActivation;
    public Capture.CaptureActivation WindowActivation { get; init; } = Capture.CaptureKeyDefaults.Current.WindowActivation;
    public Capture.CaptureMouseMap CaptureMouse { get; init; } = Capture.CaptureKeyDefaults.Current.Mouse ?? new();
    public bool ShowSelectionGuide { get; init; } = true;
    public SelectionGuideDisplay SelectionGuideDisplay { get; init; }
    public bool ShowPointerGuide { get; init; } = true;
    public bool ShowCrosshairGuide { get; init; } = true;
    public bool ShowMagnifier { get; init; }
    public int MagnifierDotCount { get; init; } = Capture.CaptureMagnifier.DefaultDotCount;
    public int MagnifierZoom { get; init; } = Capture.CaptureMagnifier.DefaultZoom;
    public bool ShareCapturePresentation { get; init; }
    public StillClipboardContent ClipboardContent { get; init; }
    public OutputDestination DefaultDestination { get; init; } = OutputDestination.Clipboard;
    public bool RecordSystemAudio { get; init; }
    public bool RecordMicrophone { get; init; }
    public string MicrophoneDeviceId { get; init; } = "";
    public string ImageEditorPath { get; init; } = "";
    public string VideoEditorPath { get; init; } = "";
    public string ImageEditorArguments { get; init; } = EditorArguments.Default;
    public string VideoEditorArguments { get; init; } = EditorArguments.Default;
    public ExternalApplication[] ImageEditors { get; init; } = [];
    public ExternalApplication[] VideoEditors { get; init; } = [];
    public string SelectedImageEditorId { get; init; } = "";
    public string SelectedVideoEditorId { get; init; } = "";

    internal CapturePresetReference? CaptureInputPreset { get; init; }
    internal CapturePresetReference? CaptureOutputPreset { get; init; }
    internal Capture.CaptureAspectRatio CaptureAspectRatio { get; init; }

    internal AppSettings ResolveEditors()
    {
        var image = ImageEditors.FirstOrDefault(a => a.Id == SelectedImageEditorId);
        var video = VideoEditors.FirstOrDefault(a => a.Id == SelectedVideoEditorId);
        return this with { ImageEditorPath = image?.Executable ?? (ImageEditors.Length == 0 ? ImageEditorPath : ""),
            ImageEditorArguments = image?.Arguments ?? ImageEditorArguments,
            VideoEditorPath = video?.Executable ?? (VideoEditors.Length == 0 ? VideoEditorPath : ""), VideoEditorArguments = video?.Arguments ?? VideoEditorArguments };
    }

    internal ExternalApplication? EditorFor(CaptureIntent intent)
    {
        bool video = intent == CaptureIntent.Recording;
        var apps = video ? VideoEditors : ImageEditors;
        string id = video ? SelectedVideoEditorId : SelectedImageEditorId;
        if (apps.Length != 0) return apps.FirstOrDefault(app => app.Id == id);
        string path = video ? VideoEditorPath : ImageEditorPath;
        return string.IsNullOrWhiteSpace(path) ? null : new ExternalApplication
        {
            Name = Path.GetFileNameWithoutExtension(path), Executable = path,
            Arguments = video ? VideoEditorArguments : ImageEditorArguments
        };
    }

    internal AppSettings MigrateEditors() => this with { SchemaVersion = 3,
        ImageEditors = Legacy(ImageEditorPath, ImageEditorArguments, "legacy-image"),
        VideoEditors = Legacy(VideoEditorPath, VideoEditorArguments, "legacy-video"),
        SelectedImageEditorId = string.IsNullOrWhiteSpace(ImageEditorPath) ? "" : "legacy-image",
        SelectedVideoEditorId = string.IsNullOrWhiteSpace(VideoEditorPath) ? "" : "legacy-video" };
    private static ExternalApplication[] Legacy(string path, string args, string id) => string.IsNullOrWhiteSpace(path) ? [] :
        [new ExternalApplication { Id = id, Name = Path.GetFileNameWithoutExtension(path), Executable = path, Arguments = args }];

    internal void Validate()
    {
        if (HistoryRetentionDays is < 0 or > CaptureHistory.MaximumRetentionDays)
            throw new ArgumentException("撮影履歴の保持日数が正しくありません。");
        if (!Enum.IsDefined(ClipboardContent)) throw new ArgumentException("静止画のコピー内容が無効です。");
        if (!Enum.IsDefined(SelectionMethod))
            throw new ArgumentException("矩形の選択方法が無効です。");
        if (!Enum.IsDefined(SelectionGuideDisplay))
            throw new ArgumentException("操作ガイドの表示先が正しくありません。");
        if (CaptureKeys is null || !Enum.IsDefined(CaptureKeys.SpaceCycle) || Capture.CaptureKeyMap.Combinations.Any(keys => !Enum.IsDefined(CaptureKeys.Resolve(keys)) || CaptureKeys.Resolve(keys) == Capture.CaptureKeyAction.SelectDesktop))
            throw new ArgumentException("撮影中のキー割り当てが正しくありません。");
        if (CaptureBeforeKeys is null || Capture.CaptureKeyMap.Combinations.Any(keys => !Capture.CaptureKeyMap.IsBeforeAction(CaptureBeforeKeys.Resolve(keys))))
            throw new ArgumentException("撮影範囲設定前のキー割り当てが正しくありません。");
        if (!Enum.IsDefined(ControlActivation) || !Enum.IsDefined(WindowActivation))
            throw new ArgumentException("撮影範囲設定前の切り替え方式が正しくありません。");
        if (CaptureMouse?.IsValid != true) throw new ArgumentException("撮影中のマウス割り当てが正しくありません。");
        if (SnapDistancePixels is < 1 or > 32768 || GridStepPixels is < 1 or > 32768)
            throw new ArgumentException("ウィンドウスナップ距離とグリッド間隔は1～32768pxで指定してください。");
        if (MagnifierDotCount is < Capture.CaptureMagnifier.MinDotCount or > Capture.CaptureMagnifier.MaxDotCount || MagnifierDotCount % 2 != 0)
            throw new ArgumentException($"拡大鏡の表示ドット数は{Capture.CaptureMagnifier.MinDotCount}～{Capture.CaptureMagnifier.MaxDotCount}の偶数で指定してください。");
        if (MagnifierZoom is < Capture.CaptureMagnifier.MinZoom or > Capture.CaptureMagnifier.MaxZoom)
            throw new ArgumentException($"拡大鏡の拡大倍率は{Capture.CaptureMagnifier.MinZoom}～{Capture.CaptureMagnifier.MaxZoom}倍で指定してください。");
        ExternalApplication.ValidateList(ImageEditors, SelectedImageEditorId);
        ExternalApplication.ValidateList(VideoEditors, SelectedVideoEditorId);
        if (VideoEditors.Any(app => app.Launch != ExternalApplicationLaunch.Executable))
            throw new ArgumentException("PNG関連付けの外部アプリは静止画専用です。");
        if (!Enum.IsDefined(NotificationClickAction)) throw new ArgumentException("通知クリックの動作が正しくありません。");
        ExternalApplication.ValidateReference(ImageEditors.Concat(VideoEditors).ToArray(), NotificationApplicationId);
        WindowCrop.Validate();
        if (!Enum.IsDefined(MetadataMode)) throw new ArgumentException("撮影情報の保存形式が正しくありません。");
        if (CapturePresets is null || CapturePresets.Length > 100 || CapturePresets.Any(p => p is null))
            throw new ArgumentException("プリセットは100件以内で指定してください。");
        foreach (var preset in CapturePresets)
        {
            preset.Validate();
            ExternalApplication.ValidateReference(ImageEditors, preset.ImageEditorId);
            ExternalApplication.ValidateReference(VideoEditors, preset.VideoEditorId);
        }
        if (CapturePresets.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != CapturePresets.Length
            || CapturePresets.Select(p => p.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != CapturePresets.Length)
            throw new ArgumentException("プリセットのIDまたは名前が重複しています。");
        if (SavedRegions is null || SavedRegions.Any(r => r is null)) throw new ArgumentException("登録範囲の設定が不正です。");
        foreach (var region in SavedRegions)
            (PresetCaptureShortcuts is null || region.Shortcut == "" ? region : region with { Shortcut = "" }).Validate();
        if (PresetSchemaVersion >= 1 && (SavedRegions.Count(p => p.IsDefault) != 1 || CapturePresets.Count(p => p.IsDefault) != 1))
            throw new ArgumentException("入力・出力それぞれ1件の既定プリセットを指定してください。");
        if (SavedRegions.Any(r => r.Id is LastRegionKeyId or LastRecipeKeyId)) throw new ArgumentException("入力プリセットのIDに、アプリが内部で使うIDは指定できません。");
        if (SavedRegions.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != SavedRegions.Length)
            throw new ArgumentException("登録範囲のIDが重複しています。");
        if (FixedWidth is < 1 or > 32768 || FixedHeight is < 1 or > 32768 || (long)FixedWidth * FixedHeight > 100_000_000)
            throw new ArgumentException("固定サイズは1～32768px、合計1億画素以内で指定してください。");
        if (!Enum.IsDefined(FixedCaptureAnchor)) throw new ArgumentException("固定サイズの基点が正しくありません。");
        RemoteHotkeyPassthrough.ValidateApplications(RemoteHotkeyApplicationNames);
        HotkeyBinding.ValidateSettings(this);
        bool usesSaveSettings = (DefaultDestination & (OutputDestination.File | OutputDestination.Pinned)) != 0;
        bool usesSaveDirectory = usesSaveSettings || DefaultDestination.HasFlag(OutputDestination.SettingsJson);
        if (usesSaveSettings) Services.FileNamePattern.Validate(FileNamePattern, OcrSeparator);
        if (usesSaveSettings && !string.IsNullOrWhiteSpace(OneOcrDirectory) && (!Path.IsPathFullyQualified(OneOcrDirectory) || OneOcrDirectory.IndexOfAny(Path.GetInvalidPathChars()) >= 0))
            throw new ArgumentException("OneOCRフォルダは絶対パスか空欄（自動検出）を指定してください。");
        if (!Enum.IsDefined(DefaultMode)) throw new ArgumentException("撮影モードが正しくありません。");
        if (!Enum.IsDefined(ScreenshotColorDepth)) throw new ArgumentException("静止画の減色指定が正しくありません。");
        if (ScreenshotPaddingColorArgb is int paddingColor && (uint)paddingColor >> 24 != 255)
            throw new ArgumentException("外側の余白色には不透明な色を指定してください。");
        if (ScreenshotPaddingPixels is < 0 or > ScreenshotPadding.MaximumPixels)
            throw new ArgumentException($"画像の余白は0～{ScreenshotPadding.MaximumPixels}pxで指定してください。");
        if (!Enum.IsDefined(NotificationCorner)) throw new ArgumentException("通知の表示位置が正しくありません。");
        if (!Enum.IsDefined(NotificationDisplay)) throw new ArgumentException("通知の表示先が正しくありません。");
        if (NotificationDurationSeconds is < 0 or > 3600) throw new ArgumentException("通知の表示時間は0～3600秒の整数で指定してください。");
        if ((DefaultDestination & ~(OutputDestination.Clipboard | OutputDestination.File | OutputDestination.ExternalApp | OutputDestination.Pinned | OutputDestination.SettingsJson)) != 0) throw new ArgumentException("送信先が正しくありません。");
        EditorArguments.Validate(ImageEditorArguments);
        EditorArguments.Validate(VideoEditorArguments);
        if (usesSaveDirectory)
        {
            if (string.IsNullOrWhiteSpace(SaveDirectory) || !Path.IsPathFullyQualified(SaveDirectory))
                throw new ArgumentException("保存先にはフォルダの絶対パスを入力してください。");
            if (SaveDirectory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || SaveDirectory.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0)
                throw new ArgumentException("保存先に使用できない文字が含まれています。");
            string fullPath = Path.GetFullPath(SaveDirectory);
            string root = Path.GetPathRoot(fullPath)!;
            if (fullPath[root.Length..].Contains(':')) throw new ArgumentException("保存先のパスが正しくありません。");
        }
        foreach (string editor in new[] { ImageEditorPath, VideoEditorPath })
        {
            if (!string.IsNullOrWhiteSpace(editor) && (!Path.IsPathFullyQualified(editor) || !editor.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("外部アプリにはexeファイルの絶対パスを指定してください。");
        }
    }

    private static string DefaultSaveDirectory()
    {
        string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures)) pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        return Path.Combine(pictures, "SSCapture");
    }
}

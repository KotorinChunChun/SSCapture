using System.Text.Json.Serialization;

namespace SSCapture.Services;

internal sealed record DisplayLayout(string Identity, string Name, Rectangle Bounds, int DpiX, int DpiY);

internal sealed record SavedRegion
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BuiltInKey { get; init; }
    public string Name { get; init; } = "範囲";
    public string Shortcut { get; init; } = "";
    public bool IsDefault { get; init; }
    public int ProfileVersion { get; init; }
    public bool UseFixedCoordinates { get; init; } = true;
    public CaptureMode Mode { get; init; } = CaptureMode.FixedRegion;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CaptureApplication? Application { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MonitorCaptureTarget? Monitor { get; init; }
    public CaptureAnchor FixedAnchor { get; init; } = CaptureAnchor.TopLeft;
    public bool FreezeFrame { get; init; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Capture.CaptureStartDelay StartDelay { get; init; }
    public bool IncludeCursor { get; init; }
    public Capture.CaptureSelectionMethod SelectionMethod { get; init; }
    public int PaddingPixels { get; init; }
    public bool RecordSystemAudio { get; init; }
    public bool RecordMicrophone { get; init; }
    public string MicrophoneDeviceId { get; init; } = "";
    public Rectangle Bounds { get; init; }
    public string? AnchorIdentity { get; init; }
    public Rectangle RelativeBounds { get; init; }
    public DisplayLayout[] Layout { get; init; } = [];

    internal void Validate()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(FixedAnchor) || !Enum.IsDefined(SelectionMethod) || !Enum.IsDefined(StartDelay)
            || PaddingPixels is < 0 or > ScreenshotPadding.MaximumPixels)
            throw new ArgumentException("入力プリセットの取得条件が正しくありません。");
        if (MicrophoneDeviceId is null || MicrophoneDeviceId.Length > 4096 || MicrophoneDeviceId.Any(char.IsControl))
            throw new ArgumentException("入力プリセットのマイク識別子が正しくありません。");
        if (Mode == CaptureMode.Application)
        {
            if (UseFixedCoordinates || Application is null)
                throw new ArgumentException("取得条件の「対象アプリ」で、起動中のウィンドウを登録してください。");
            Application.Validate();
        }
        if (Mode == CaptureMode.Monitor)
        {
            if (UseFixedCoordinates || Monitor is null)
                throw new ArgumentException("取得条件の「対象モニター」で、撮影するモニターを登録してください。");
            Monitor.Validate();
        }
        if (UseFixedCoordinates) RegionCoordinates.ValidateSaved(this);
        else
        {
            if (string.IsNullOrWhiteSpace(Id) || Id.Length > 128 || Id.Any(char.IsControl) || string.IsNullOrWhiteSpace(Name) || Name.Length > 120 || Name.Any(char.IsControl))
                throw new ArgumentException("入力プリセットの名前またはIDが正しくありません。");
            _ = HotkeyBinding.Parse(Shortcut);
            Capture.CaptureGeometry.ValidateFixedSize(Bounds.Size);
        }
    }
    /// <summary>撮影時の設定情報に記録する、このプリセットのIDと名前。</summary>
    internal CapturePresetReference Reference => new(Id, Name);

    internal AppSettings Apply(AppSettings settings) => settings with
    { DefaultMode = UseFixedCoordinates ? CaptureMode.FixedRegion : Mode, FixedWidth = Bounds.Width, FixedHeight = Bounds.Height,
        FixedCaptureAnchor = FixedAnchor, FreezeFrame = FreezeFrame, IncludeCursor = IncludeCursor, SelectionMethod = SelectionMethod, ScreenshotPaddingPixels = PaddingPixels,
        RecordSystemAudio = RecordSystemAudio, RecordMicrophone = RecordMicrophone, MicrophoneDeviceId = MicrophoneDeviceId };
    internal static SavedRegion FromSettings(string name, AppSettings settings) => new()
    { Name = name, ProfileVersion = 2, UseFixedCoordinates = false, Mode = settings.DefaultMode,
        Bounds = new(0, 0, settings.FixedWidth, settings.FixedHeight), FixedAnchor = settings.FixedCaptureAnchor,
        FreezeFrame = settings.FreezeFrame, IncludeCursor = settings.IncludeCursor, SelectionMethod = settings.SelectionMethod, PaddingPixels = settings.ScreenshotPaddingPixels,
        RecordSystemAudio = settings.RecordSystemAudio, RecordMicrophone = settings.RecordMicrophone, MicrophoneDeviceId = settings.MicrophoneDeviceId };
}

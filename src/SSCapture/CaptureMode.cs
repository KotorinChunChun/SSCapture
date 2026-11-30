namespace SSCapture;

public enum CaptureMode { Rectangle, Window, FullScreen, Freeform, FixedRegion, Scroll, Application, Monitor }

public static class CaptureModeExtensions
{
    /// <summary>アプリ指定とモニター全体は、入力プリセットで決めた対象を範囲選択画面を経ずに撮影する。</summary>
    public static bool IsPresetTarget(this CaptureMode mode) => mode is CaptureMode.Application or CaptureMode.Monitor;
}

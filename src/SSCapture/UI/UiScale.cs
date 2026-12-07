namespace SSCapture.UI;

// 設定画面の寸法を表示倍率に合わせる。
// 画面の寸法は100%（96dpi）の値で書き、組み立てた後にWinFormsの自動拡大でまとめて表示倍率に合わせる。
internal static class UiScale
{
    // 表示倍率の確認用（テスト専用）。1.5にすると、100%の画面で150%表示の文字の大きさと配置を再現する。
    internal static float Simulated { get; set; } = 1F;

    // 寸法を書いた基準（96dpi）。再現時は基準を下げ、100%の画面でも倍率分だけ拡大させる。
    internal static SizeF DesignDimensions => new(96F / Simulated, 96F / Simulated);

    // 組み立てた後に文字の大きさから計算する寸法（100%の値）を、現在の表示倍率の値にする。
    internal static int Logical(Control control, int value) =>
        (int)Math.Round(value * control.DeviceDpi / 96F * Simulated);

    // 自動拡大の後に、文字の大きさから計算している寸法を計算し直す。
    internal static void RefreshMetrics(Control root)
    {
        if (root is IScaledLayout layout) layout.RefreshLayoutMetrics();
        foreach (Control child in root.Controls) RefreshMetrics(child);
    }
}

// 文字の大きさから寸法を計算する部品。自動拡大の後に計算し直し、拡大を二重にかけない。
internal interface IScaledLayout
{
    void RefreshLayoutMetrics();
}

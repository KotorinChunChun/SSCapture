namespace SSCapture;

// 公開版はX.Y.Z、または同じ機能の修正版としてX.Y.Z.N（N≥1）。表記はKotorinToysのToolVersionに合わせる。
internal static class AppVersion
{
    // 4つ目が0なら3つの数字、1以上なら4つの数字で表す。
    public static string Display(Version version) =>
        version.Revision > 0
            ? $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}.{version.Revision}"
            : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";

    public static string Current => Display(typeof(AppVersion).Assembly.GetName().Version!);
}

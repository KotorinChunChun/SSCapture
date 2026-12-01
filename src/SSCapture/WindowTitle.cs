namespace SSCapture;
internal static class WindowTitle
{
    public static string Create(string? screen = null)
    {
        var product = "SSCapture - ver " + AppVersion.Current;
        return string.IsNullOrWhiteSpace(screen) ? product : screen + " - " + product;
    }
}

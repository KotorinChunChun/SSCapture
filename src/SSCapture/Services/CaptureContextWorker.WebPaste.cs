using System.Runtime.InteropServices;

namespace SSCapture.Services;

internal static partial class CaptureContextWorker
{
    private static WebPasteFocus? ReadWebPasteFocus(IAutomation automation)
    {
        var native = WebPasteInput.ReadForeground();
        if (native is null || !WebPasteInput.IsBrowser(native.Value.Window)) return null;
        IElement? focused = null;
        ITreeWalker? walker = null;
        IElement? current = null;
        try
        {
            focused = automation.Focused();
            if (focused is null || focused.Property(30008) is not true || focused.Property(30019) is not false ||
                focused.Property(30010) is not true) return null;
            bool documentFocused = focused.Property(30003) is 50030;
            bool editFocused = focused.Property(30003) is 50004 && (focused.PropertyEx(30046, true) switch
            {
                false => true,
                true => false,
                _ => focused.Property(30096) is int state && (state & 0x40) == 0
            });
            if (!documentFocused && !editFocused) return null;
            string? name = editFocused ? focused.Property(30005) as string : null;
            string? id = editFocused ? focused.Property(30011) as string : null;
            string focusId = string.Join('.', focused.RuntimeId());
            walker = automation.RawViewWalker();
            current = focused;
            // 最も近い文書だけを使う。別サイトの埋め込みフレームの入力欄を外側のURLで許可しない。
            for (int depth = 0; current is not null && depth < 20; depth++)
            {
                if (current.Property(30003) is 50030)
                {
                    string? url = current.Property(30045) as string;
                    if (string.IsNullOrEmpty(url) && current.Property(30093) is string legacyValue) url = legacyValue;
                    if (url is null || url.Length > 4096 || native != WebPasteInput.ReadForeground()) return null;
                    return new(native.Value.Window, native.Value.Focus, url, documentFocused, Limit(name), Limit(id), focusId);
                }
                var parent = walker.Parent(current);
                if (!ReferenceEquals(current, focused)) Marshal.ReleaseComObject(current);
                current = parent;
            }
            return null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally
        {
            if (current is not null && !ReferenceEquals(current, focused)) Marshal.ReleaseComObject(current);
            if (walker is not null) Marshal.ReleaseComObject(walker);
            if (focused is not null) Marshal.ReleaseComObject(focused);
        }

        static string? Limit(string? value) => value is { Length: > 120 } ? null : value;
    }
}

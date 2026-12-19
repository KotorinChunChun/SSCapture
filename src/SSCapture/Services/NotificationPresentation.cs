namespace SSCapture.Services;

// 通知の内容だけを決定する。表示、ファイル生成、起動、画像の所有権は扱わない。
internal sealed record NotificationPresentation(string Message, bool HasFailure,
    string? SavedFile, ExternalApplication? Editor, string RepeatHint, string? Heading = null)
{
    internal static NotificationPresentation Create(CaptureDelivery result, AppSettings current, bool hasPendingImage)
    {
        string? savedFile = result.Completed.HasFlag(OutputDestination.File) ? result.SavedPath : null;
        var app = ResolveApplication(result, current);
        bool canEdit = result.HasSuccess && app is not null
            && (result.SavedPath is not null || result.NotificationPath is not null || result.PrepareNotificationFile is not null || hasPendingImage);

        string? key = HotkeyBinding.Parse(current.LastRecipeShortcut) is { } repeat ? KeyDisplay.Binding(repeat) : null;
        string repeatHint = key is null ? "" : result.Intent == CaptureIntent.Recording
            ? $"直前の静止画設定で再撮影するキー: {key}"
            : $"直前の設定で再撮影するキー: {key}";

        if (!result.HasFailure || !result.HasSuccess)
            return new(result.Message, result.HasFailure, savedFile, canEdit ? app : null, repeatHint,
                result.HasFailure ? "出力に失敗" : null);

        // 成否が混在する通知だけ並べ替える。CLIの文面と再実行対象は元の結果のまま。
        var failure = result with { Completed = OutputDestination.None, CaptureDescription = null };
        var success = result with { Failed = OutputDestination.None, FolderOpenFailed = false, MetadataFailed = false };
        string message = failure.Message + Environment.NewLine + success.Message;
        return new(message, true, savedFile, canEdit ? app : null, repeatHint, FailureHeading(result));
    }

    private static string FailureHeading(CaptureDelivery result)
    {
        List<string> names = [];
        if (result.Failed.HasFlag(OutputDestination.Clipboard)) names.Add("コピー");
        if (result.Failed.HasFlag(OutputDestination.File)) names.Add("ファイル保存");
        if (result.Failed.HasFlag(OutputDestination.ExternalApp)) names.Add("外部アプリへの送信");
        if (result.Failed.HasFlag(OutputDestination.Pinned)) names.Add("ピン留め");
        if (result.Failed.HasFlag(OutputDestination.SettingsJson)) names.Add("設定JSONの保存");
        if (result.FolderOpenFailed) names.Add("フォルダ表示");
        if (result.MetadataFailed) names.Add("撮影情報JSONの保存");
        return names.Count switch
        {
            0 => "一部の出力に失敗",
            1 => $"{names[0]}に失敗",
            _ => $"{names[0]}など{names.Count}件に失敗"
        };
    }

    internal static ExternalApplication? ResolveApplication(CaptureDelivery result, AppSettings current)
    {
        var applications = EditorsFor(result.Intent, current);
        var registered = applications.FirstOrDefault(app => app.Id == current.NotificationApplicationId);
        if (registered is not null) return registered;

        var captured = result.CaptureSettings;
        if (captured is null) return null;
        bool video = result.Intent == CaptureIntent.Recording;
        string id = video ? captured.SelectedVideoEditorId : captured.SelectedImageEditorId;
        var original = (video ? captured.VideoEditors : captured.ImageEditors).FirstOrDefault(app => app.Id == id);
        var available = applications.FirstOrDefault(app => app.Id == id);
        return original is not null && original == available ? available : null;
    }

    private static IEnumerable<ExternalApplication> EditorsFor(CaptureIntent intent, AppSettings settings) =>
        intent == CaptureIntent.Screenshot ? settings.ImageEditors :
            settings.VideoEditors.Where(app => app.Launch == ExternalApplicationLaunch.Executable);

    internal static ExternalApplication[] ScreenshotEditors(AppSettings settings, ExternalEditor editor) =>
        EditorsFor(CaptureIntent.Screenshot, settings).Where(editor.CanOpen).ToArray();
}

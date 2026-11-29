using System.Text.Json.Serialization;

namespace SSCapture.Services;

// 値2は旧版で廃止した起動方式。設定移行用に空けておく。
internal enum ExternalApplicationLaunch { Executable, SnippingToolPng, Web = 3, InstalledWebApp }

internal sealed record ExternalApplication
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BuiltInKey { get; init; }
    public string Name { get; init; } = "";
    public string Executable { get; init; } = "";
    public ExternalApplicationLaunch Launch { get; init; }
    public string Arguments { get; init; } = EditorArguments.Default;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WebUrl { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int WebDelaySeconds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WebAutoPaste { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WebPasteControlName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InstalledWebAppId { get; init; }
    internal bool UsesWebClipboard => Launch is ExternalApplicationLaunch.Web or ExternalApplicationLaunch.InstalledWebApp;
    public override string ToString() => Name;
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name) || Name.Length > 80)
            throw new ArgumentException("外部アプリ名は1～80文字で指定してください。");
        if (!Enum.IsDefined(Launch)) throw new ArgumentException("外部アプリの起動方式が正しくありません。");
        if (UsesWebClipboard)
        {
            if (Executable != "" || Arguments != EditorArguments.Default || WebDelaySeconds is < 0 or > 60)
                throw new ArgumentException("WebアプリはURLと0～60秒の起動待ち時間を指定してください。");
            if (Launch == ExternalApplicationLaunch.InstalledWebApp)
            {
                if (!InstalledWebApps.IsAppId(InstalledWebAppId))
                    throw new ArgumentException("インストール済みPWAの一覧から選んでください。");
            }
            else if (InstalledWebAppId is not null)
                throw new ArgumentException("通常のWebアプリにはPWAのIDを指定できません。");
            if (Launch == ExternalApplicationLaunch.Web || WebAutoPaste || WebUrl is not null) _ = GetWebUri();
            if (WebPasteControlName is { Length: > 120 } || WebPasteControlName?.Any(char.IsControl) == true)
                throw new ArgumentException("貼り付け先の名前は120文字以内で指定してください。");
            return;
        }
        if (WebUrl is not null || WebDelaySeconds != 0 || WebAutoPaste || WebPasteControlName is not null || InstalledWebAppId is not null)
            throw new ArgumentException("URLと起動待ち時間はWebアプリ専用です。");
        if (Launch != ExternalApplicationLaunch.Executable)
        {
            if (Executable != "" || Arguments != EditorArguments.Default)
                throw new ArgumentException("PNGの関連付けを使うアプリに実行ファイル・引数は指定できません。");
            return;
        }
        if (!Path.IsPathFullyQualified(Executable) || !Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("外部アプリにはexeファイルの絶対パスを指定してください。");
        EditorArguments.Validate(Arguments);
    }

    internal Uri GetWebUri()
    {
        if (!Uri.TryCreate(WebUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") || uri.Host.Length == 0 || uri.UserInfo.Length != 0)
            throw new ArgumentException("認証情報を含まないHTTPまたはHTTPSのURLを指定してください。");
        return uri;
    }

    internal static void ValidateList(ExternalApplication[] apps, string selected)
    {
        if (apps is null || apps.Length > 50 || apps.Any(a => a is null)) throw new ArgumentException("外部アプリは用途ごとに50件以内です。");
        foreach (var app in apps) app.Validate();
        if (apps.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != apps.Length ||
            apps.Select(a => a.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != apps.Length)
            throw new ArgumentException("外部アプリのIDまたは名前が重複しています。");
        ValidateReference(apps, selected);
    }

    internal static void ValidateReference(ExternalApplication[] apps, string? id)
    {
        if (!string.IsNullOrEmpty(id) && !apps.Any(a => a.Id == id)) throw new ArgumentException("参照中の外部アプリを削除できません。既定・出力プリセットの選択を変更してください。");
    }
}

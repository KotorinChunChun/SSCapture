# Windows標準のcurlで.NETの公式情報を取得し、接続と転送の両方に上限を設ける。
function Get-OfficialRuntimeMetadata {
    param([Parameter(Mandatory)][ValidateSet('8.0', '10.0')][string]$Channel)
    $url = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/$Channel/releases.json"
    $json = & (Join-Path $env:SystemRoot 'System32/curl.exe') --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --connect-timeout 15 --max-time 60 --retry 2 $url
    if ($LASTEXITCODE -ne 0) { throw ".NET $Channel の公式情報を取得できません。" }
    $metadata = ($json -join "`n") | ConvertFrom-Json -AsHashtable
    if ($metadata['channel-version'] -ne $Channel -or $metadata['latest-runtime'] -notmatch ('^' + [regex]::Escape($Channel) + '\.\d+$')) {
        throw ".NET $Channel の公式情報が不正です。"
    }
    return $metadata
}

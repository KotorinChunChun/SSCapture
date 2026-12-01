# Release規則

[README](../README.md) / [ビルド手順](../docs/DEVELOPERS_GUIDE.md) / [検証状況](validation.md)

## 識別情報・配布形式

| 項目 | 値 |
| --- | --- |
| リポジトリ | `KotorinChunChun/SSCapture`、main |
| 対象の版・タグ | `tool.json` の `version` / `v<version>`。`X.Y.Z`、または同じ機能の修正版の`X.Y.Z.N`（Nは1〜65535） |
| AppId | `KotorinToys.SSCapture` |
| 導入先の既定 | `{localappdata}\Programs\SSCapture` |
| 対象 | Windows 11 x64、ユーザー単位 |
| 形式 | Inno Setupインストーラー、.NET 10 Desktop Runtime同梱 |
| 公開状態 | 未署名のprereleaseを継続 |
| 公開用出力先 | `release/v<version>/`、Git除外 |

対象版の変更点は[リリースノート](../docs/releases/)、確認した操作と条件は[版別報告](history/)を参照する。

公開対象のコミットを確定し、新しい発行先で公開用セットアップと目録を生成して検査する。既存候補を版別logsへ退避する。正式導入済みのアプリは設定・履歴を保持して公開版へ更新し、再起動を確認する。

v0.1.0の公開EXEを実行せず、SHA256照合とヘッダー展開でAppId・導入先を確認した。AppIdと導入先を引き継ぎ、旧設定を読み込めるようにする。セットアップは既存導入先を引き継ぎ、保守補助が稼働中のSSCaptureの正常終了を確認してから更新する。撮影・録画・出力などで終了できない場合は作業を終えて再試行する。 [更新・再インストールの復旧手順](../docs/recovery.md)

`data`、利用者の`tools`、撮影ファイルはインストーラーの上書き・アンインストール対象にしない。設定移行のために利用者のJSONを配布物へ混ぜない。署名の追加・配布形式変更・外部公開は別の明示指示で行う。

## 生成と検査

```powershell
pwsh -File scripts/setup-package.ps1
pwsh -File scripts/package.ps1
```

公開の明示指示を受けた生成では `pwsh -File scripts/package.ps1 -PublicRelease` を使い、目録をpublished/unsigned-public-buildとして生成する。この指定だけでは外部公開しない。未公開の検証用生成は従来どおり指定なしとする。

通常テスト後、新規発行先から生成する。FFmpeg/FFprobe/OneOCR/onnxruntime・個人設定・PDBを除外し、版とランタイム同梱を検査する。公開対象はセットアップEXE、`SSCapture-packages.json`、`SSCapture-SHA256SUMS.txt`の3ファイルとする。発行・展開の作業データと検証ログは版別の`logs/`に残す。目録には未署名の公開用ビルドを表す`signature=unsigned-public-build`を記録する。

再生成するとインストーラーのタイムスタンプ等によりSHA256は変わり得る。公開するEXEと同時生成したJSON・SHA256SUMSを組で扱う。GitHubへ掲載済みの版・タグ・成果物は上書きせず、変更時は次の版を作る。機能が同じ修正版は第4セグメントの版（例: v0.1.14.1）にする。KotorinToysは4つの数字の版に対応した版（v0.1.26以降）でなければ修正版を認識しないため、KotorinToysの対応版を先に公開する。

使用ツールは[公式Inno Setup 6.2.2](https://github.com/jrsoftware/issrc/releases/tag/is-6_2_2)と[innoextractのWindowsビルド](https://github.com/UserUnknownFactor/innoextract_win/releases/tag/670)。取得物のSHA256はsetup-package.ps1に固定する。展開のみ行い、システムのインストール・PATH・証明書ストアを変更しない。ライセンスと配布元は[THIRD_PARTY.md](../THIRD_PARTY.md)に記録する。

## 公開前の確認

- 要求・実装報告は最初から対象版の`dev/history/vX.Y.Z/`へ記録し、現行文書のリンク・版を整合させる。公開後に文書を移動しない。
- Releaseビルド・通常回帰・ビルドスクリプトのfixture検証を成功させ、実機測定との境界をvalidation.mdに残す。
- 配布物の版、同梱ランタイム、除外物、JSON・SHA256SUMSとの一致を確認する。インストールを実行していない場合は報告にその範囲を残す。
- `git diff --check`、クリーンな作業ツリー、`git fetch origin`後の分岐なしを確認する。
- ローカル常駐版の更新を行う場合は正常終了し、個人設定を保持して再起動する。

## 明示指示を受けて公開するとき

以下は準備完了だけでは実行しない。GitHub CLI認証済みのPowerShell 7で、対象ブランチ・未使用タグ・EXEのSHA256を再確認して実行する。

```powershell
git fetch origin --prune
git status --short
git rev-list --left-right --count origin/main...HEAD
$version = (Get-Content tool.json -Raw | ConvertFrom-Json).version
$tag = "v$version"
$output = "release/$tag"
$setup = Join-Path $output "SSCapture-$version-setup.exe"
$catalog = Join-Path $output 'SSCapture-packages.json'
$checksums = Join-Path $output 'SSCapture-SHA256SUMS.txt'
Get-FileHash $setup -Algorithm SHA256
git push origin main
$releaseCommit = git rev-parse HEAD
gh release create $tag $setup $catalog $checksums --repo KotorinChunChun/SSCapture --target $releaseCommit --title "SSCapture $tag (beta)" --notes-file "docs/releases/$tag.md" --prerelease
```

mainだけをプッシュする。不要な過去タグの一括送信・force pushを行わない。Release作成後はタグの対象コミット、3資産のサイズ・SHA256、ノートを確認し、実公開URLを報告する。

# 開発・ビルド・更新手順

[README](../README.md) / [使い方](../docs/usage.md) / [検証状況](validation.md)

コマンドはリポジトリのルートで、PowerShell 7の `pwsh` を使って実行します。このフォルダだけがGit管理の対象です。

## 版別の開発記録

- [共通ルール](../AGENTS.md) / [対応しない事項](reject.md) / [検証の手順書](../.claude/skills/sscapture-verify/SKILL.md)
- [公開用ビルド手順](../docs/DEVELOPERS_GUIDE.md) / [Release規則](RELEASE_RULE.md)

| 版 | 状態 | 要求 | 実装計画・報告 |
| --- | --- | --- | --- |
| v0.1.15 | 開発中・未公開（`feature/v0.1.14`）。設定画面の150%表示と操作の見直し | [要求](history/v0.1.15/v0.1.15-req.md) | [実装計画・報告](history/v0.1.15/v0.1.15-imp.md) |
| v0.1.14.1 | 開発中・未公開。v0.1.14の修正版（変更はv0.1.15にも含まれる） | [要求](history/v0.1.14/v0.1.14-req.md)（2026年12月1日追記） | [実装計画・報告](history/v0.1.14/v0.1.14-imp.md)（2026年12月1日追記） |
| v0.1.14 | 公開済みの最新版 | [要求](history/v0.1.14/v0.1.14-req.md) | [実装計画・報告](history/v0.1.14/v0.1.14-imp.md) |
| v0.1.13 | 公開済み | [要求](history/v0.1.13/v0.1.13-req.md) | [実装計画・報告](history/v0.1.13/v0.1.13-imp.md) |
| v0.1.4 | 公開済み（当初のv0.2.0案を統合） | [要求](history/v0.1.4/v0.1.4-req.md) | [実装計画・報告](history/v0.1.4/v0.1.4-imp.md)、[進捗・検証ケース](history/v0.1.4/v0.1.4-task.md) |
| その他のv0.1.0〜v0.1.12 | 完了 | [history](history/) の各版のフォルダ | |

版は `vX.Y.Z` の通常の連番を使います。公開済みの版と同じ機能の修正版は `vX.Y.Z.N` とし、記録は機能の版のフォルダへ日付付きで追記します。過去の `v0.YYYYMMDD.Z` の文書（`dev/v0.20261010.*`）は履歴として移動しません。新しい版の要求・計画は、最初から `dev/history/vX.Y.Z/vX.Y.Z-req.md`・`vX.Y.Z-imp.md` に記録し、必要な場合にだけ `vX.Y.Z-task.md` を作成します。フェーズごとに検証結果を記録し、問題がなければコミットします。却下事項にはユーザーが明示したものだけを記録し、未検証項目は [validation.md](validation.md) に分けます。

## 主要構成と変更時の不変条件

| 場所 | 役割・守ること |
| --- | --- |
| `src/SSCapture/TrayApplicationContext.cs` | 常駐・ショートカット・画面・出力の調停。UI更新はUIスレッドへ戻し、処理中の二重開始を防ぐ |
| `src/SSCapture/Capture` | 画面取得と選択。座標は負座標を含む物理ピクセル。撮影開始時の画面固定ONのときは選択UI表示前、OFFのときはUIを閉じた後に取得する |
| `src/SSCapture/Recording` | 録画区間・音声時刻・FFmpegプロセス。一時停止時間を完成動画へ含めず、音声トグルは今回のセッションだけへ適用する |
| `src/SSCapture/Services` | 設定、OCR、命名、保存、独立出力、履歴、通知。成功済み出力と未完了・失敗の出力を区別する |
| `src/SSCapture/UI` | 設定・OCR・範囲・履歴・録画のWinForms画面。データ処理の結果と所有権を明確にし、システムダイアログを追加しない |
| `tests/SSCapture.Tests` | 通常の合成テストと明示指定するスモークを分離。通常実行で実画面・実録音・個人クリップボードを扱わない |

### 撮影セッションのファイル分担

`CaptureSession.SelectAsync` が作る `SessionController` は、次の部分クラスに分かれています。テストが非公開のフィールド名をリフレクションで参照するため、フィールドを別のファイルへ移すのは構いませんが、名前は変えないでください。

| ファイル | 受け持つ処理 |
| --- | --- |
| `CaptureSession.cs` | 入口の `SelectAsync`、状態、コンストラクタ、撮影中メニューの生成、入出力プリセットの適用、モニター制限、画面の取り直し、マウス・キー入力、確定と取消 |
| `CaptureSession.BeforeModes.cs` | 撮影範囲を決める前のキーで、コントロール選択・ウィンドウ撮影を「押している間だけ」または「単押しで切り替え」で有効にする処理と、元の撮り方への復帰 |
| `CaptureSession.Controls.cs` | コントロールの選択・プレビュー・ドラッグ合成 |
| `CaptureSession.GuidePlacement.cs` | 画面右下の操作ガイドを表示するモニターの決定と追従 |
| `CaptureSession.Optics.cs` | ウィンドウ・コントロールの四辺をホイールで調整する余白 |
| `CaptureSession.Precision.cs` | 2点クリック、拡大鏡・配信表示の切り替え、矢印キーによる1ドット移動 |
| `CaptureSession.OperationHints.cs` | ポインタ横の操作ガイドに出す操作ヒント |
| `CaptureSession.TargetHints.cs` | ポインタ横の操作ガイドに出す撮影対象（ウィンドウ名・モニター・座標） |

- `CaptureSession.SelectAsync` はSTAのUIスレッドから呼びます。セッションがSnapshotを所有・解放し、呼び出し元が返却された `CaptureOutcome` を解放します。非同期出力は所有する画像のコピーを使い、処理完了前に元データを解放しないようにします。保存OFFの履歴はメモリー内だけに保持します。
- 録画の開始・停止・音声切替は既存のゲートで直列化します。デバイス初期化・取得終了待ちをUIスレッドへ依存させず、停止時に映像・音声の取得を解放します。音声OFF区間の生音をWAVへ残さず、途中で音源を追加しても同じ区間時計で無音を補います。失敗時の区間原本・作業ファイルは回収用に保持します。
- `OutputRouter` はコピー・保存・外部アプリの結果を独立して扱います。OCR命名より先に成功したコピーを、確定・キャンセル時にやり直しません。元の撮影日時と、命名画面で編集されたファイル名日時を混同しないようにします。
- `DeliveryWait` はOCR入力待ちと出力の10秒待機を調停します。入力中には出力の期限を適用せず、入力終了後の期限切れでも出力そのものをキャンセルしません。実処理の例外・キャンセルを待機期限切れとして扱わないようにします。
- `AtomicFile` は設定・前回範囲の同一ディレクトリ内での一時ファイル作成・flush・原子的置換を共通化します。各Storeの検証、JSON形式、旧設定移行は維持し、失敗時に元ファイルを失わないようにします。設定の読込だけで元のJSONを書き換えません。

## 環境準備

対象はWindows 11 x64、.NET 10 Windows Formsです。ローカルSDKの既定版は10.0.402（`scripts/setup-sdk.ps1` の指定版）、録画エンジンはFFmpeg 9.0.2、音声ライブラリはNAudio.Wasapi 3.1.0です。配布元とライセンスは [THIRD_PARTY.md](../THIRD_PARTY.md) に記録しています。

```powershell
pwsh -File scripts/setup-sdk.ps1
pwsh -File scripts/setup-media.ps1
```

SDKは公式配布のSHA512、FFmpegは指定アーカイブのSHA256を確認します。依存物は `.tools` 内に置き、システムのPATHは変更しません。SDKの版はプロジェクトルートを基点に照会し、既存のローカルSDKが指定版と異なる場合、`setup-sdk.ps1` はエラーで終了します。自動更新や既存環境の削除は行いません。

## 検証だけを行う

```powershell
pwsh -File scripts/test.ps1
pwsh -File scripts/test-build.ps1
```

`test.ps1` はテストプロジェクトのNuGet復元、Releaseビルド、通常テストを行います。`test-build.ps1` は生成したfixtureによるビルド手順の安全性検証で、実際の常駐プロセスや個人の `data` は操作しません。

必要な検証を追加する場合:

```powershell
pwsh -File scripts/test-media.ps1
pwsh -File scripts/test-ocr.ps1
```

これらは `--no-restore` で実行するため、先に `test.ps1` を成功させます。メディア検証には `setup-media.ps1` で配置したFFmpeg/ffprobeが必要です。生成映像・生成音声だけを使い、実画面・マイクは取得しません。OCR検証は本機のOneOCRで生成した日英文字画像を認識します。対応するSnipping Toolのエンジン/モデルが必要で、実画面をOCRする試験ではありません。

実マウス・キーによる合成画面の操作検証は別指定です。

```powershell
pwsh -File scripts/test.ps1 -Interactive
```

実行前に常駐版をトレイから終了し、実行中はPC操作を控えます。このテストは入力操作を行いますが、画面の画像取得・クリップボード変更は行いません。別途UI画像を確認する場合も、撮影は検証対象ウィンドウ内に限定します。実機確認と合成テストの結果は分けて記録します。

## 発行と常駐版の更新

設定の「バージョン情報」に表示する更新日は、`src/SSCapture/SSCapture.csproj` の `ProductUpdatedOn` に日本時間の日付を記録します。開発中のベータ版では `ProductChannel` を `beta` とし、GitHubのリリースタイトルとリリースノートの見出しにも `(beta)` を付けます。

撮影・録画・OCRやファイル処理が完了してから、利用者がトレイの「終了」で常駐版を終了します。ビルドスクリプトはプロセスを自動停止しません。

```powershell
pwsh -File scripts/build.ps1
```

NuGet復元が済んでおり、再復元を省く場合は次の指定を使います。

```powershell
pwsh -File scripts/build.ps1 -NoRestore
```

`build.ps1` の順序は次のとおりです。

1. 依存ファイル・ライセンスと、対象の常駐アプリ／FFmpeg／ffprobe／dotnet・corerunホストの稼働を検査する。不足・稼働、または必要な稼働情報を確認できない場合は発行前に終了する。
2. テストプロジェクトを復元する（`-NoRestore` では省略）。
3. テストプロジェクトをReleaseビルドし、通常テストを `--no-build --no-restore` で実行する。
4. 依存ファイル・ライセンスと対象プロセスの稼働を再検査する。
5. 検証済みのReleaseを `--no-build` で従来の `artifacts/app` へ発行し、メディア実行ファイルとライセンスをコピーする。

実行中と報告された場合は、その処理の終了を確認してからやり直します。稼働確認は自動停止の代わりではありません。更新後は次のコマンドで起動し、タイトル・製品バージョンと、設定・前回範囲が保持されたことを確認して記録します。

```powershell
pwsh -File scripts/start.ps1 -Settings
```

## 範囲選択画面の実モニター配置検証

通常テストのビルド後、次のコマンドで実モニターごとの配置を確認できます。単色の検証画面が短時間表示されます。画面撮影・音声取得・クリップボード変更は行いません。

```powershell
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --overlay-placement-smoke
```

FancyZonesの「新規ウィンドウを現在のアクティブモニターへ移動」が有効な環境では、表示後の物理座標・クライアントサイズ・自動移動印を確認します。FancyZonesが停止中の成功は、FancyZonesとの併用確認を意味しません。通常テストでは、非表示の実HWNDとハンドル再作成後のツールウィンドウ属性を確認します。

開始画面限定設定とポインタ制限の実機検証は次のコマンドで行います。単色の選択画面を表示して実ポインタを動かすため、実行中はPC操作を控えてください。画面画像・音声・クリップボードは取得しません。

```powershell
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --selection-monitor-smoke
```

各実モニターで設定ON/OFF、4辺からのポインタ逸脱防止、確定・Esc・非アクティブ化・設定へ移動・画像取得例外の終了経路を確認します。終了後は元のポインタ位置と制限へ戻します。

## 選択操作の実入力検証

専用の合成画面で修飾キー・中断・メニュー・単押し・撮影タイミングを確認します。実行中はPC操作を控えてください。通常テストをビルドした後に実行します。実デスクトップ画像・音声・クリップボードは取得しません。前面ウィンドウを確認できないときは入力を中止します。

```powershell
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --selection-input-smoke
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --window-hit-smoke
```

## ペイントと具体的な通知の実機検証

通常テストをビルドした後、生成PNGだけを使って保存ON/OFFの実ペイント起動を確認します。検証用に新規作成されたウィンドウだけを正常終了し、開始前のペイントは保持します。通知試験は短時間の実表示・折返し・画面取得除外を確認します。デスクトップ画像・個人クリップボード・音声は取得しません。

```powershell
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --paint-launch-smoke C:/develop/test/SSCapture/dev/temp/paint-launch-check
dotnet tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --capture-target-toast-smoke
```

## ファイルと配布の扱い

| 場所 | 内容 |
| --- | --- |
| `artifacts/app` | ローカル発行先。利用後は個人設定・作業データも含み得る |
| `.tools` | SDK、NuGetキャッシュ、FFmpegなどのローカル依存物 |
| 実行ファイル横の `data/settings.json` | 個人設定 |
| 実行ファイル横の `data/last-region.json` | 前回の撮影範囲 |
| 実行ファイル横の `data/work` | 外部アプリ／動画クリップボード用ファイル、録画の作業・回収用ファイル |
| 実行ファイル横の `data/oneocr` | 本機のOneOCRエンジン/モデルのローカルキャッシュ |

依存バイナリ・生成物・個人設定・撮影データはGitへ追加しません。OneOCRのMicrosoft DLL/モデルはGitにもビルド時の配布ファイルにも含めません。利用済みの `artifacts/app` はそのまま再配布できるフォルダではありません。今回、配布パッケージの生成や個人データのフォルダ移行は追加していません。

自動起動の登録・解除は [利用案内](../docs/usage.md) を参照してください。初期状態では登録せず、アプリフォルダを移した場合は再登録が必要です。

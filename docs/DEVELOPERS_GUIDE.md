# ビルド手順

[README](../README.md) / [開発・更新手順](../dev/development.md) / [Release規則](../dev/RELEASE_RULE.md)

Windows 11 x64、PowerShell 7、Gitを使います。コマンドはリポジトリのルートで実行します。

## 準備

```powershell
git clone https://github.com/KotorinChunChun/SSCapture.git
cd SSCapture
pwsh -File scripts/setup-sdk.ps1
```

.NET 10 SDKは`.tools`へ配置し、公式SHA512と照合します。既に利用できる.NET 10 SDKがあれば`common.ps1`が使用します。システムのPATHは変更しません。

## 通常検証

```powershell
pwsh -File scripts/test.ps1
pwsh -File scripts/test-build.ps1
```

通常テストは合成画像・注入した処理を使い、実画面撮影・実録音・個人クリップボード操作を行いません。実入力や機器の検証は[開発手順](../dev/development.md)の専用コマンドで別に実施します。

機能別に実行するには `-Suite` を指定します。通知の試験は、保存済み・未保存・保存失敗でのボタンとクリック領域の切り替え、サムネイルのドラッグ操作、一時PNGの生成や取り消しを確認します。

`-Suite` は修正中に早く確かめるためのもので、完了の判定には全体の `scripts/test.ps1` を使います。変更前後でテストごとの成否を比べる手順と、失敗が環境によるものかを切り分ける手順は[検証の手順書](../.claude/skills/sscapture-verify/SKILL.md)にあります。

```powershell
pwsh -File scripts/test.ps1 -Suite Notification -OutputPath dev/history/v0.1.11/logs/notification-cli/tests
pwsh -File scripts/test.ps1 -Suite Output
pwsh -File scripts/test.ps1 -Suite Recording
pwsh -File scripts/test.ps1 -Suite Startup
```

### 実デスクトップのCLI検証

ロックを解除したWindowsデスクトップで、試験中に他のマウス・キー操作を行わずに実行します。テストは専用画面を使い、対象が前面にない場合は入力を中止します。

```powershell
$run = 'dev/history/v0.1.11/logs/native-tests'
pwsh -File scripts/test.ps1 -NativeSmoke Selection -OutputPath "$run/tests"
pwsh -File scripts/test.ps1 -NativeSmoke Notification -OutputPath "$run/tests"
pwsh -File scripts/test.ps1 -NativeSmoke Monitors -OutputPath "$run/tests"
pwsh -File scripts/test.ps1 -NativeSmoke Placement -OutputPath "$run/tests"
```

- `Selection` は方向ロックの解除、Spaceの対角切替、メニュー終了と画面再取得失敗からの復帰、WGCでの対象ウィンドウ取得とPNG保存を検査します。
- `Notification` は本文の透過、フォルダ操作、未保存画像のダブルクリックと生成PNG、前回結果の表示とフォーカス維持を検査します。フォルダと編集アプリの呼び出しは試験内で受け取ります。
- `Monitors` と `Placement` は接続中のモニターを使って選択制限と物理座標を検査します。

同じテストDLLで外部アプリへ専用の画像・動画を渡したり、専用ウィンドウを一定時間録画したりできます。フォトとClipchampへのファイル受け渡しはWindowsの「プログラムから開く」の登録を使います。ファイルを受け取った後の表示やサインイン状態は対象アプリの画面で確認します。録画テストは専用ウィンドウの400×240pxを取得し、途中で一時停止・再開します。出力の寸法、色、音声トラック数、録画時間を照合します。最後のWAV引数を付けたときだけ試験音を再生し、PC音と既定のマイクを同時に有効にして録画中のマイク切り替えを検査します。

```powershell
$test = "$run/tests/SSCapture.Tests.dll"
dotnet $test --store-editor-open photos "$run/sample.png"
dotnet $test --store-editor-open clipchamp "$run/sample.mp4"
dotnet $test --recording-desktop-smoke artifacts/app/tools/ffmpeg.exe artifacts/app/tools/ffprobe.exe "$run/recording" 120
dotnet $test --recording-desktop-smoke artifacts/app/tools/ffmpeg.exe artifacts/app/tools/ffprobe.exe "$run/audio-check" 12 "$run/test-tone.wav"
```

ほかに `Command`、`Pinned`、`Preset`、`Recipe`、`Snap`、`Menu` を指定できます。通知からExplorerやOfficeへの実際のドロップと、他アプリが前面にある場合のフォーカスは実機で確認します。

### ブラウザー内のコントロール検証

後片付けの回帰は `dotnet $test --browser-job-tests "$run/browser-jobs"` で実行できます。テスト用の親子プロセスで、通常終了、例外、ランナーの強制終了後に残存プロセスがないことを確認します。

実ブラウザーでDOMを確認する場合は、利用者が明示した専用デスクトップで `dotnet $test --browser-control-smoke --interactive $browser "$run/browser-ui"` を実行します。`$browser` にはChromeまたはEdgeの実行ファイルの絶対パスを指定します。実行ごとに新しいゲスト用プロファイルを作り、初回案内を抑制します。Windowsのジョブでテストのブラウザーと子プロセスをまとめて終了し、通常の終了時にはジョブ内の残存数がゼロになるまで確認します。 [Windowsのジョブオブジェクト](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
画面固定の実入力は、専用デスクトップで `dotnet $test --frozen-browser-smoke --interactive $browser "$run/browser-ui"` を実行します。ブラウザーの外から撮影を開始し、テストページのボタン表示を変えた後にCtrl＋クリックします。プレビューと撮影範囲、クリップボードの画像を開始時の画素と照合します。実クリップボードを一時的に使います。通常のWindowsアプリでのCtrl・Winは `dotnet $test --frozen-window-smoke --interactive` で検証します。
Edgeの文字ラベルは `dotnet $test --frozen-browser-label-smoke --interactive $browser "$run/browser-label" span` で検証します。末尾の引数は `span`、`label`、`button`、`span-compact`、`label-compact` から選べます。短い文字のケースではページ左上に配置し、ブラウザー側の候補との重なりを検査します。撮影開始後に検証ページの色を変更し、選択枠・プレビュー・撮影結果・クリップボードを開始時の画像と照合します。

### 撮影CLIの保存を検証する

`pwsh -File scripts/test.ps1 -Suite Command` では合成画像を使い、座標、入力プリセットの余白、出力プリセットの保存フォルダ、完成パスと終了コードを検証できます。

実プロセスで確認するときは、試験用に新規発行した `SSCapture.exe` と依存ファイルを使います。例では版別ログに `app` を発行し、その実行ファイルの隣に試験用の `data/settings.json` を作ります。

```powershell
$run = Join-Path $PWD.Path ('dev/history/v0.1.11/logs/capture-cli-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $run 'app'
. ./scripts/common.ps1
Invoke-Dotnet publish src/SSCapture/SSCapture.csproj -c Release -r win-x64 --self-contained true '-p:RestoreConfigFile=NuGet.Config' -o $app
$data = New-Item -ItemType Directory -Path (Join-Path $app 'data')
$saved = Join-Path $run '試験の保存先'
@{
    SchemaVersion = 3
    PresetSchemaVersion = 1
    NotificationDurationSeconds = 0
    KeepHistory = $false
    SavedRegions = @(@{
        Id = 'fixture-input'; Name = '試験入力'; IsDefault = $true; ProfileVersion = 2
        Mode = 'Rectangle'; UseFixedCoordinates = $false; PaddingPixels = 2
        Bounds = @{ X = 0; Y = 0; Width = 64; Height = 40 }
    })
    CapturePresets = @(@{
        Id = 'fixture-output'; Name = '試験出力'; IsDefault = $true
        Destination = 'File'; SaveDirectory = $saved; FileNamePattern = 'fixture.{ext}'
    })
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $data.FullName 'settings.json') -Encoding utf8NoBOM
```

撮影用の単色ウィンドウを前面に置き、64×40px全体がそのウィンドウの内側に入る左上の物理座標を指定します。

```powershell
$x = [int](Read-Host '左上の物理X座標')
$y = [int](Read-Host '左上の物理Y座標')
$stdout = Join-Path $run 'stdout.txt'
$stderr = Join-Path $run 'stderr.txt'
$process = Start-Process -FilePath (Join-Path $app 'SSCapture.exe') -WindowStyle Hidden -Wait -PassThru `
    -ArgumentList @('--capture-region', $x, $y, 64, 40, '--input-preset', 'fixture-input', '--output-preset', 'fixture-output') `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$process.ExitCode
Get-Content -LiteralPath $stdout,$stderr -Encoding utf8
Get-Item -LiteralPath (Join-Path $saved 'fixture.png')
```

成功時は終了コード0と、標準出力に `保存しました: <絶対パス>` が返ります。画像は上下左右に2pxの余白を含む68×44pxです。不明なプリセットIDは終了コード1と標準エラーで分かります。選択方式のキャンセルは終了コード2です。

## ローカルで実行する

```powershell
pwsh -File scripts/setup-media.ps1
pwsh -File scripts/build.ps1
pwsh -File scripts/start.ps1 -Settings
```

発行先は`artifacts/app`です。既存の常駐版をトレイから終了してからビルドします。ビルドは対象プロセスを自動停止せず、依存物・稼働検査、通常テスト、発行の順で進みます。ローカル版にはFFmpeg/FFprobeをコピーし、.NET 10 Desktop Runtimeは別途必要です。SDKにもDesktop Runtimeを含みます。

## 公開用インストーラーを生成する

```powershell
pwsh -File scripts/setup-package.ps1
pwsh -File scripts/package.ps1
```

`setup-package.ps1`は公式Inno Setup 6.2.2と展開ツールをSHA256照合後、`.tools`へ展開します。システムへのインストール・レジストリ登録は行いません。指定版が配置済みなら再取得しません。

`package.ps1`は通常テスト後、毎回新しい`dev/history/vX.Y.Z/logs/package-<識別子>/app`へWindows x64用ランタイム同梱版を発行します。テストも同じ作業先の`tests`へ分離し、起動中の検証画面を上書きしません。利用中の`artifacts/app`や`data`は配布元に使いません。FFmpeg/FFprobe、OneOCR、PDB、個人設定を含めず、`release/vX.Y.Z/`へ次の3ファイルを生成します。

- `SSCapture-X.Y.Z-setup.exe`
- `SSCapture-packages.json`
- `SSCapture-SHA256SUMS.txt`

版は`tool.json`から取得し、実行ファイル・アセンブリ・ランタイム同梱を検査します。同じ機能の修正版は`X.Y.Z.N`（例: 0.1.14.1）とし、作業先は機能の版の`dev/history/vX.Y.Z/logs/`、出力先は`release/vX.Y.Z.N/`になります。実プッシュ・タグ・Release公開は行いません。公開時は[Release規則](../dev/RELEASE_RULE.md)に従います。

明示された公開用生成のみ `-PublicRelease` を指定します。目録の公開状態と未署名種別が切り替わりますが、外部公開は別工程です。生成setupは非実行展開し、発行元と両配置の全ファイル・目録を照合します。秘密情報検査と公式最新ランタイム版の検査が完了しない場合は生成を止めます。

同梱ライセンスはNAudio、実際に使用した.NET Runtime Pack、Inno Setupから取得します。Inno Setup用の`.iss`は日本語を正しく扱うためUTF-8 BOM付きで保存します。

### 管理者用撮影キー補助の検証ビルド

Visual Studio Build ToolsのC++ツールチェーン、Windows SDK、MdVisualizerと共通の開発者署名を使います。署名済みのNative AOT単体EXEと照合用の目録を、版別ログの新しいフォルダに出力します。

```powershell
pwsh -File scripts/build-hotkey-bridge.ps1 -SigningModule ../MdVisualizer/scripts/MsixSigning.psm1
```

検証用ビルドに続く工程は、補助の署名者・SHA-256の照合、管理者だけが更新できる `%ProgramFiles%\KotorinToys\SSCaptureHotkeyBridge` への配置、KotorinToysによる専用予約です。予約は同じユーザーの対話セッション、引数 `--startup`、作業フォルダは保護された配置先に固定します。通常権限のSSCaptureの管理 `status` に出る `hotkeyBridgePid` が実行中の補助と一致すると、撮影キーの受付が準備できたと判断できます。


## READMEの撮影

設定画面の全ページの画像は `--settings-gallery` で作り直します。手順は[設定画面一覧](settings.md#画像の作り直し)にあります。

[使い方の「撮影中の画面」](usage.md#撮影中の画面)にある4枚（1枚目はREADMEにも掲載）は、設定画面の画像を作った後に、リポジトリのルートで次のコマンドを実行して作り直します。架空のデスクトップ（設定画面の画像とサンプルの資料の窓）を背景にし、マウス操作は撮影セッションへ直接渡すので、実際の画面・マウス・キーは使いません。撮影画面と操作ガイドは画面取得から除外されているため、ウィンドウに自分自身を描かせて画像にします。実行中は数秒間、画面の左上に撮影画面が表示されます。

```powershell
.tools/dotnet/dotnet.exe tests/SSCapture.Tests/bin/Release/net10.0-windows10.0.19041.0/SSCapture.Tests.dll --capture-scene-gallery docs/images/readme
```

[操作風景動画](operation-videos.md)のGIFは、実際のマウス・キー入力と画面録画で作ります。**実行中はPCを操作できない**ため、利用者が指示したときだけ実行します。主モニターが1280×720か1920×1080（どちらも左上0,0）で、`ffmpeg.exe`がPATHにあることが条件です。常駐中のSSCaptureとその設定に触れないよう、録画専用のフォルダへ本体をビルドし、その隣の`data/settings.json`をこのコマンドが作ります（撮影操作の共有表示ON、効果音OFF、作業フォルダへのファイル保存、グリッド間隔50px、拡大鏡20×20ドット・10倍、Spaceの基点「四方と中心」、画面右下の操作ガイドOFF、スクロール撮影と固定サイズ560×480の入力プリセット）。目印のない既存の設定は上書きしません。

```powershell
# MSBuildは相対パスのOutputPathをプロジェクトのフォルダから解決するため、絶対パスにする。
$run = Join-Path $PWD 'dev/history/v0.1.11/logs/operation-demo'
pwsh -c ". ./scripts/common.ps1; Invoke-Dotnet build src/SSCapture/SSCapture.csproj -c Release '-p:OutputPath=$run/app/' --nologo"
pwsh -c ". ./scripts/common.ps1; Invoke-Dotnet build tests/SSCapture.Tests/SSCapture.Tests.csproj -c Release '-p:OutputPath=$run/tests/' --nologo"
.tools/dotnet/dotnet.exe "$run/tests/SSCapture.Tests.dll" --operation-demo-recording "$run/work" "$run/app/SSCapture.exe" docs/images/operations
```

- 架空のデスクトップ（壁紙、申請フォーム、資料の窓）を全画面に出し、`SSCapture.exe --capture-select`を場面ごとに起動して操作します。撮影画面は画面取得から除外されているため、共有表示を`gdigrab`で録画します。動画はHD（1280×720）で、等倍で録画します。
  - 1280×720のモニターでは、モニター全体を録画します。全画面の背景が前面にある間はWindowsがタスクバーを背面に下げます。タスクバーが手前に出たままなら録画を始めず、録画中に出た場合も中止します（どちらも終了コード3）。そのときはタスクバーを自動的に隠す設定にしてから実行します。
  - 1920×1080のモニターでは、モニターの左上の1280×720を録画します。スクロール撮影の操作窓は作業領域の右下に出るため、その場面だけは作業領域の右下の1280×720を録画します。どちらの範囲にもタスクバーはかかりません。
- 上の字幕と下のキー表示の帯にSSCaptureの案内が重ならないよう、SSCaptureを起動するときに環境変数`SSCAPTURE_PRESENTATION_AREA`（画面座標の`x,y,幅,高さ`）で、録画範囲から上の字幕と下のキー表示の帯を除いた範囲を渡します。SSCaptureは指定があるときだけ、ポインタ横の案内と拡大鏡をこの範囲の内側に置きます。指定がない通常の利用では、モニター全体を使います。
- どの場面も、撮影結果の画像を動画の最後に約3秒つなげます。表示枠より大きい結果は縮め、小さい結果は画素を補間せずに2倍まで拡大します。縦長の結果（スクロール撮影）は等倍のまま上から下へ流します。
- 押したままの修飾キーは、撮影画面が閉じた時点で離します（保存の完了は待ちません）。
- 録画用の設定・場面の並び・結果の表示方法は、通常のテスト（`OperationDemoTests`）で確かめます。アプリ側の変更で録画が壊れていないかを、録画の前に確認できます。
- 架空のデスクトップの背景もSSCaptureからは通常のウィンドウに見え、申請フォームと資料の窓を所有しています。Winを押している間にポインタが背景の上にあると、背景と全部の窓がまとめて対象になるため、Winの場面では窓の上へ移ってからWinを押し、窓の間の隙間も通りません。背景を入力透過にして候補から外すと、裏にある実際の窓が対象になって録画に映るため、その方法は使いません。
- 場面IDを末尾に並べると、その場面だけを録り直します（例: `ctrl-control fixed-size`）。全23場面で約12分かかります。
- 録画中に実際のマウス・キー操作を検出するか、対象外の窓が前面に出ると、押したままのキーを離して中止します（終了コード3）。SSCaptureが撮影せずに終了した場合も失敗にします。
- 字幕付きのMP4と元の録画は作業フォルダ（Git除外）に残ります。GIFは掲載前に内容を目視で確認します。
- GIFはインストーラーに同梱しません。同梱する`docs/usage.md`では、`scripts/managed-payload.ps1`の`Copy-ManagedDocuments`が、同梱しない画像への参照を公開版のGitHubへのリンクに置き換えます。

同梱するREADMEや利用ガイドの画像を追加・改名したときは、`scripts/managed-payload.ps1` の `Get-ManagedDocumentImages` も更新します。登録した画像はインストール先でも参照できます。

先に`pwsh -File scripts/test.ps1 -Suite Preset`と同じ`-Suite Menu`を実行します。専用のビルド出力を使い、設定はSSCapture.exeの`--ui-preview`、範囲と撮影メニューはSSCapture.Tests.exeの`--capture-menu-preview <専用出力先>`で開きます。後者は合成画像を使い、実画面取得とクリップボード操作をしません。

範囲確定後は専用先のPNGと寸法を読み戻して確認します。この手順では合成画像の出力を検証します。

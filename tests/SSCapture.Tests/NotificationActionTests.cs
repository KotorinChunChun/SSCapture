using System.Reflection;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;
internal static partial class Program
{
    static void NotificationActionTests()
    {
        Run("未保存の通知はWebアプリへ元の画像をコピーしてからURLを開く", () =>
            WithServiceDirectory(directory => RunNotificationTask(async () =>
            {
                using var image = new Bitmap(12, 6);
                image.SetPixel(1, 1, Color.Lime);
                var app = new ExternalApplication { Name = "Web", Launch = ExternalApplicationLaunch.Web, WebUrl = "https://example.invalid/" };
                var settings = new AppSettings { ImageEditors = [app], NotificationApplicationId = app.Id };
                var toast = new FakeCaptureToast();
                var opened = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                string? copied = null;
                using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(),
                    timer: new FakeFeedbackTimer(), externalEditor: new(info => opened.TrySetResult(info.FileName),
                        copyImage: bitmap =>
                        {
                            Equal(image.Size, bitmap.Size);
                            copied = bitmap.GetPixel(1, 1).Name;
                            return Task.CompletedTask;
                        }, delay: _ => throw new Exception("0秒で待機した")));
                feedback.Notify(new(CaptureIntent.Screenshot, OutputDestination.Clipboard, OutputDestination.None,
                    NotificationImage: new NotificationImage(image, directory)), settings);
                toast.Actions!.Edit!();
                Equal(app.WebUrl, await opened.Task.WaitAsync(TimeSpan.FromSeconds(5)));
                Equal(image.GetPixel(1, 1).Name, copied);
                Check(!Directory.EnumerateFileSystemEntries(directory).Any(), "通知からのWeb出力で一時ファイルを作成した");
            })));
        Run("静止画通知で種別の合う登録先を選び、移動済み保存画像は撮影時の名前で再生成", () =>
            WithServiceDirectory(directory => RunNotificationTask(async () =>
            {
                using var image = new Bitmap(12, 6);
                string saved = CaptureStorage.SavePng(image, directory, DateTimeOffset.Now, "saved.png");
                using var scratch = new NotificationImage(image, TemporaryHandoff.DirectoryFor(directory),
                    new(new("{region}_{##}.png", DateTimeOffset.Now, CaptureIntent.Screenshot, Region: "通知"), null, ""));
                var toast = new FakeCaptureToast();
                var opened = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var valid = new ExternalApplication { Name = "静止画", Executable = Environment.ProcessPath! };
                var missing = new ExternalApplication { Name = "削除済み", Launch = ExternalApplicationLaunch.SnippingToolPng };
                var video = new ExternalApplication { Name = "動画", Executable = Environment.ProcessPath! };
                var settings = new AppSettings { ImageEditors = [valid, missing], VideoEditors = [video], NotificationApplicationId = video.Id };
                using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(),
                    timer: new FakeFeedbackTimer(), externalEditor: new(info => opened.TrySetResult(info.ArgumentList.Single()), _ => null));
                feedback.Notify(new(CaptureIntent.Screenshot, OutputDestination.File, OutputDestination.None,
                    SavedPath: saved, NotificationImage: scratch), settings);
                var actions = toast.Actions!;
                Check(actions.Edit is null, "動画編集アプリが静止画の通常編集に出た");
                var choice = actions.Editors!.Single();
                Equal(valid.Name, choice.Name);
                string moved = Path.Combine(directory, "moved.png");
                File.Move(saved, moved);
                choice.Open();
                string handoff = await opened.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Equal("通知_01.png", Path.GetFileName(handoff));
                Check(File.ReadAllBytes(moved).SequenceEqual(File.ReadAllBytes(handoff)), "移動済み原本とPNGが一致しない");
            })));
        Run("OCRメニューは成功した静止画にだけ表示し未保存・編集アプリなしでも使える", () =>
            WithServiceDirectory(directory =>
            {
                using var image = new Bitmap(12, 6);
                var toast = new FakeCaptureToast();
                var settings = new AppSettings { ImageEditors = [] };
                using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(),
                    timer: new FakeFeedbackTimer());
                feedback.Notify(new(CaptureIntent.Screenshot, OutputDestination.Clipboard, OutputDestination.None,
                    NotificationImage: new NotificationImage(image, directory)), settings);
                var actions = toast.Actions!;
                Check(actions.CopyText is not null && actions.CopyTable is not null, "未保存画像のOCRが使えない");
                using var form = new CaptureToastForm(_ => new(true, null), _ => { }, () => (new Rectangle(0, 0, 1000, 800), 96));
                form.SetActions(actions);
                Check(form.TryShow("コピーしました", false, NotificationCorner.BottomRight, out var warning), warning ?? "表示失敗");
                var host = (ToastActionForm)typeof(CaptureToastForm).GetField("actionHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var menu = (ContextMenuStrip)typeof(ToastActionForm).GetField("editorMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
                Check(menu.Items["NotificationCopyText"] is not null && menu.Items["NotificationCopyTable"] is not null, "OCR項目がない");
                feedback.ShowPreviousScreenshot(settings);
                Check(toast.Actions!.CopyText is null && toast.Actions.CopyTable is null, "参考表示にOCRが出た");
                feedback.Notify(new(CaptureIntent.Recording, OutputDestination.File, OutputDestination.None), settings);
                Check(toast.Actions!.CopyText is null && toast.Actions.CopyTable is null, "動画にOCRが出た");
            }));
        Run("通知のサムネイルを左ダブルクリックしたときだけ割り当て済みの編集を実行する", () =>
        {
            using var thumbnail = new Bitmap(44, 24);
            using var form = new CaptureToastForm(_ => new(true, null), _ => { }, () => (new Rectangle(0, 0, 1000, 800), 96));
            int edits = 0;
            form.SetActions(new(null, () => edits++, "", thumbnail, (_, _) => Task.CompletedTask));
            Check(form.TryShow("コピーしました", false, NotificationCorner.BottomRight, out var warning), warning ?? "表示失敗");
            var host = (ToastActionForm)typeof(CaptureToastForm).GetField("actionHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            var preview = (PictureBox)host.Controls.Find("NotificationDragImage", true).Single();
            var doubleClick = typeof(Control).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            doubleClick.Invoke(preview, [new MouseEventArgs(MouseButtons.Right, 2, 4, 4, 0)]);
            Equal(0, edits);
            doubleClick.Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 2, 4, 4, 0)]);
            doubleClick.Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 2, 4, 4, 0)]);
            Equal(1, edits);
        });
        Run("通知9位置は旧enum値を保ち負座標・DPI・拡張高さで作業領域に収まる", () =>
        {
            Equal(0, (int)NotificationCorner.BottomRight); Equal(1, (int)NotificationCorner.BottomLeft);
            Equal(9, Enum.GetValues<NotificationCorner>().Length);
            foreach (int dpi in new[] { 96, 144, 192 })
            {
                var work = new Rectangle(-2560, -1440, 2560, 1400);
                var positions = Enum.GetValues<NotificationCorner>().Select(p => CaptureToastForm.PlaceSize(work, dpi, p, new(700, 280))).ToArray();
                Equal(9, positions.Distinct().Count()); Check(positions.All(work.Contains), "領域からはみ出し");
                var center = positions[(int)NotificationCorner.Center];
                Equal(work.X + (work.Width - center.Width) / 2, center.X); Equal(work.Y + (work.Height - center.Height) / 2, center.Y);
            }
        });
        Run("通知の本文は常時透過し独立ホストは2ボタンの矩形だけ入力を受ける", () =>
        {
            using var form = new CaptureToastForm(_ => new(true, null), _ => { }, () => (new Rectangle(-1920, -100, 1920, 1040), 144));
            form.SetActions(new(() => { }, () => { }, "直前の設定で再撮影: Ctrl+F11"));
            Check(form.TryShow("コピーが完了しました", false, NotificationCorner.Center, out var warning, () => throw new Exception("本文は起動しない")), warning ?? "表示失敗");
            var flags = (CreateParams)typeof(CaptureToastForm).GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            Check((flags.ExStyle & 0x20) != 0, "旧クリック引数で本文が不透過に戻る");
            var host = (ToastActionForm)typeof(CaptureToastForm).GetField("actionHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            var actionFlags = (CreateParams)typeof(ToastActionForm).GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
            Check((actionFlags.ExStyle & 0x20) == 0 && (actionFlags.ExStyle & 0x08000000) != 0, "ボタンが透過またはアクティブ化");
            Check(host.Region is not null && !host.Region.IsVisible(1, 1), "ボタン外が入力を遮断");
            foreach (Control button in host.Controls.OfType<Button>().Where(b => b.Name is "NotificationOpenFolder" or "NotificationEdit"))
            {
                Check(host.ClientRectangle.Contains(button.Bounds), "ボタンがつぶれる/はみ出す");
                Check(host.Region!.IsVisible(button.Left + button.Width / 2, button.Top + button.Height / 2), "ボタンが入力領域にない");
                Check(!host.Region.IsVisible(button.Left, button.Top), "角丸の外側がクリックを吸収する");
            }
            Check(!host.ShowInTaskbar, "タスクバーに表示");
            form.Hide(); Check(!host.Visible, "撮影前にボタンだけ残留");
        });
        Run("通知の再利用で保存成功時だけフォルダボタンを表示し未保存のドラッグ領域を保つ", () => WithServiceDirectory(directory =>
        {
            using var image = new Bitmap(16, 8);
            string saved = CaptureStorage.SavePng(image, directory, DateTimeOffset.Now, "saved.png");
            using var form = new CaptureToastForm(_ => new(true, null), _ => { }, () => (new Rectangle(0, 0, 1920, 1080), 144));
            using var feedback = new CaptureFeedback(createToast: () => form, sound: new FakeCompletionSound(), timer: new FakeFeedbackTimer());
            var settings = new AppSettings { PlayCaptureSound = false };
            foreach (var (completed, failed, path, showFolder) in new[]
            {
                (OutputDestination.File, OutputDestination.None, (string?)saved, true),
                (OutputDestination.Clipboard, OutputDestination.None, null, false),
                (OutputDestination.Clipboard, OutputDestination.File, null, false),
                (OutputDestination.File, OutputDestination.None, saved, true)
            })
            {
                feedback.Notify(new(CaptureIntent.Screenshot, completed, failed, SavedPath: path,
                    NotificationImage: new(image, directory)), settings);
                Check(feedback.LastWarning is null, feedback.LastWarning ?? "通知を準備できない");
                var host = (ToastActionForm)typeof(CaptureToastForm).GetField("actionHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var folder = host.Controls.Find("NotificationOpenFolder", true).Single();
                var copyPath = host.Controls.Find("NotificationCopyPath", true).Single();
                var preview = (PictureBox)host.Controls.Find("NotificationDragImage", true).Single();
                var styles = (CreateParams)folder.GetType().GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(folder)!;
                Equal(showFolder, (styles.Style & 0x10000000) != 0);
                var copyStyles = (CreateParams)copyPath.GetType().GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(copyPath)!;
                Equal(showFolder, (copyStyles.Style & 0x10000000) != 0);
                Equal(showFolder, host.Region!.IsVisible(folder.Left + folder.Width / 2, folder.Top + folder.Height / 2));
                Check(preview.Image is not null && preview.Cursor == Cursors.Hand && host.Region.IsVisible(preview.Left + 2, preview.Top + 2),
                    "サムネイルからドラッグできない");
                Equal(saved, Directory.EnumerateFiles(directory).Single());
            }
        }));
        Run("通知の小画像と長文はDPIごとに重ならず本文だけ透過する", () =>
        {
            using var thumbnail = new Bitmap(44, 20);
            foreach (int dpi in new[] { 96, 144, 192 })
            {
                using var form = new CaptureToastForm(_ => new(true, null), _ => { }, () => (new Rectangle(-1920, -200, 1920, 1440), dpi));
                form.SetActions(new(() => { }, () => { }, "直前の設定で再撮影するキー: Ctrl+Shift+F11", thumbnail,
                    Retry: () => { }, CopyPath: () => { }));
                Check(form.TryShow("コピーしました。\n保存しました。\n外部アプリを開きました。\nDISPLAY2 / 1920×1080px", false, NotificationCorner.BottomRight, out var warning), warning ?? "表示失敗");
                foreach (Control child in Descendants(form)) _ = child.Handle;
                LayoutTree(form);
                var host = (ToastActionForm)typeof(CaptureToastForm).GetField("actionHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var preview = host.Controls.Find("NotificationDragImage", true).Single();
                var label = form.Controls.Find("CaptureToastMessage", true).Single();
                Rectangle textBounds = form.RectangleToClient(label.RectangleToScreen(label.ClientRectangle));
                Check(preview.Right <= textBounds.Left && form.ClientRectangle.Contains(preview.Bounds), "画像と本文が重なる");
                Check(host.Region!.IsVisible(preview.Left + 2, preview.Top + 2), "画像がクリック透過");
                foreach (var button in host.Controls.OfType<Button>())
                    Check(preview.Bottom < button.Top && form.ClientRectangle.Contains(button.Bounds), "画像とボタンが重なる");
                var buttons = host.Controls.OfType<Button>().ToArray();
                Check(!buttons.SelectMany((button, i) => buttons.Skip(i + 1).Select(other => button.Bounds.IntersectsWith(other.Bounds))).Any(overlap => overlap),
                    "再実行ボタンが他のボタンと重なる");
                Size measured = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Check(measured.Height <= label.Height, $"DPI{dpi}: 本文が欠ける");
                Check(form.Region is not null && !form.Region.IsVisible(0, 0), "角丸がない");
            }
        });
        Run("通知の小画像はクリックでは開始せずドラッグ操作を一度だけ受け付ける", () =>
        {
            using var image = new Bitmap(44, 24);
            using var host = new ToastActionForm(_ => new(true, null), false);
            int drags = 0; CancellationToken token = default;
            Check(host.Prepare(new(100, 100, 392, 168), 96, new(null, null, "Ctrl+F11", image,
                (_, gesture) => { drags++; token = gesture; return Task.CompletedTask; }), out var warning), warning ?? "表示準備失敗");
            var preview = host.Controls.Find("NotificationDragImage", true).Single();
            void Mouse(string method, Point point) => typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);
            Mouse("OnMouseDown", new(10, 10)); Mouse("OnMouseUp", new(10, 10)); Equal(0, drags);
            Mouse("OnMouseDown", new(10, 10)); Mouse("OnMouseMove", new(11, 10)); Equal(0, drags);
            Mouse("OnMouseMove", new(30, 30)); Mouse("OnMouseMove", new(35, 35)); Equal(1, drags);
            Check(!token.IsCancellationRequested, "開始時点で取り消される");
            Mouse("OnMouseUp", new(35, 35)); Check(token.IsCancellationRequested, "ボタンを離しても古い操作が生存");
            Mouse("OnMouseDown", new(10, 10)); Mouse("OnMouseMove", new(30, 30)); Equal(2, drags);
            host.Clear(); Check(token.IsCancellationRequested, "通知消去後も操作が生存");
        });
        Run("通知の操作ホスト除外に失敗したら本文も表示しない", () =>
        {
            var handles = new HashSet<nint>(); int shown = 0;
            using var form = new CaptureToastForm(h => { handles.Add(h); return new(handles.Count == 1, "操作窓の除外失敗"); }, _ => shown++, () => (new Rectangle(0, 0, 1920, 1080), 96));
            form.SetActions(new(() => { }, () => { }, "未設定"));
            Check(!form.TryShow("完了", false, NotificationCorner.BottomRight, out string? warning), "操作窓が保護されないまま表示");
            Equal(0, shown); Check(warning?.Contains("除外失敗") == true && !form.Visible, "fail-closedでない");
        });
        Run("通知ボタンの可否は保存結果と登録アプリで決まり旧クリック指定に依存しない", () => WithServiceDirectory(directory =>
        {
            var app = new ExternalApplication { Id = "image", Name = "編集", Executable = Environment.ProcessPath! };
            var settings = new AppSettings { ImageEditors = [app], SelectedImageEditorId = app.Id, NotificationClickAction = NotificationClickAction.None, LastRecipeShortcut = "Ctrl+F11" };
            var toast = new FakeCaptureToast();
            using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(), timer: new FakeFeedbackTimer());
            using var bitmap = new Bitmap(3, 2);
            feedback.Notify(new(CaptureIntent.Screenshot, OutputDestination.Clipboard, OutputDestination.None,
                NotificationImage: new(bitmap, directory), CaptureSettings: settings), settings);
            Check(toast.Activate is null && toast.Actions!.OpenFolder is null && toast.Actions.Edit is not null, "Clipboard通知の可否が不正");
            Check(toast.Actions!.RepeatHint.Contains("Ctrl＋F11"), "再実行キーがない");
            feedback.Notify(new(CaptureIntent.Recording, OutputDestination.File, OutputDestination.None, SavedPath: "video.mp4", CaptureSettings: settings), settings with { LastRecipeShortcut = "" });
            Check(toast.Actions!.OpenFolder is not null && toast.Actions.Edit is null, "画像アプリを動画の既定として流用");
            Equal("", toast.Actions.RepeatHint);
            Equal<ExternalApplication?>(null, NotificationPresentation.ResolveApplication(new(CaptureIntent.Screenshot, OutputDestination.Clipboard, OutputDestination.None, CaptureSettings: settings), settings with { ImageEditors = [] }));
        }));
        Run("保存済みの通知だけから実在するファイルの絶対パスをコピーする", () => WithServiceDirectory(directory =>
        {
            string saved = Path.Combine(directory, "撮影 1.png"), moved = Path.Combine(directory, "撮影 2.png");
            using var image = new Bitmap(4, 4);
            image.Save(saved, System.Drawing.Imaging.ImageFormat.Png);
            var toast = new FakeCaptureToast();
            var copied = new List<string>();
            using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(),
                timer: new FakeFeedbackTimer(), copyPathText: copied.Add);
            var settings = new AppSettings();
            var result = new CaptureDelivery(CaptureIntent.Screenshot, OutputDestination.File, OutputDestination.None,
                SavedPath: Path.Combine(directory, ".", Path.GetFileName(saved)));
            feedback.Notify(result with { Completed = OutputDestination.Clipboard, Failed = OutputDestination.File }, settings);
            Equal<Action?>(null, toast.Actions!.CopyPath);
            feedback.Notify(result, settings);
            toast.Actions!.CopyPath!();
            Equal(saved, copied.Single());
            feedback.Notify(result with { SavedPath = saved }, settings);
            File.Move(saved, moved);
            feedback.UpdateSavedPath(saved, moved);
            toast.Actions!.CopyPath!();
            Equal(moved, copied.Last());
            feedback.Notify(result with { SavedPath = moved }, settings);
            var copy = toast.Actions!.CopyPath!;
            File.Delete(moved);
            copy();
            Equal(2, copied.Count);
            Check(feedback.LastWarning?.Contains("保存ファイルが見つかりません") == true, "消失を報告しない");
            feedback.Notify(result, settings);
            Equal<Action?>(null, toast.Actions!.CopyPath);
        }));
        Run("通知の設定画面は9候補と編集アプリだけを表示し旧クリック選択を除去", () =>
        {
            using var form = new SettingsForm(new AppSettings(), _ => null, _ => { }, () => []);
            Equal(9, ((ComboBox)form.Controls.Find("NotificationCorner", true).Single()).Items.Count);
            Check(!form.Controls.Find("NotificationClickAction", true).Any(), "旧本文クリック設定が残る");
            Check(form.Controls.Find("NotificationApplication", true).Single().Enabled, "アプリ選択が無効");
        });
        Run("通知は外部アプリ出力の実ファイルと撮影時アプリを使い直せる", () => WithOutputDirectory(directory => RunOutputTask(async () =>
        {
            CaptureDelivery? delivered = null; var app = new ExternalApplication { Id = "edit", Name = "編集", Executable = Environment.ProcessPath! };
            using var router = new OutputRouter(Path.Combine(directory, "work"), launch: _ => { }, delivered: value => delivered = value);
            using var image = OutputImage();
            var settings = OutputSettings(directory) with { ImageEditors = [app], SelectedImageEditorId = app.Id };
            await router.ScreenshotAsync(image, OutputDestination.ExternalApp, settings);
            Check(delivered!.NotificationPath is not null && File.Exists(delivered.NotificationPath), "起動済み実ファイルを保持しない");
            using var notificationImage = delivered.NotificationImage;
            Check(notificationImage is not null, "ドラッグ画像とプレビューがない");
            Equal(app, NotificationPresentation.ResolveApplication(delivered, settings));
        })));
    }
}

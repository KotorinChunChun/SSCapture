using System.Drawing.Imaging;
using System.Reflection;
using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    static partial void HistoryUiTests()
    {
        Run("履歴の保存ファイル操作は復元・移動・消失と選択変更を区別し再コピーを保つ", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "画像 1,2.png");
            string moved = Path.Combine(directory, "移動先.png");
            using var bitmap = new Bitmap(4, 3);
            bitmap.Save(path, ImageFormat.Png);
            var storage = new CaptureHistoryStorage(Path.Combine(directory, "履歴"));
            using (var original = new CaptureHistory(storage: storage))
            {
                original.Configure(true, 0, true);
                original.Add(bitmap, path, DateTimeOffset.Now.AddSeconds(-1));
                original.Add(bitmap, null, DateTimeOffset.Now);
            }
            using var history = new CaptureHistory(storage: storage);
            history.Configure(true, 0, true, restore: true);
            var calls = new List<string>();
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー"), () => [], (_, _) => Task.FromResult("編集"),
                revealFile: file => calls.Add("表示 " + file), copyPath: file => calls.Add("コピー " + file));
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            var menu = list.ContextMenuStrip!;
            var reveal = menu.Items["HistoryRevealFile"]!;
            var copy = menu.Items["HistoryCopyPath"]!;
            Check(list.Items[0]!.ToString()!.Contains("履歴のみ") && list.Items[1]!.ToString()!.Contains("画像ファイル保存済み"), "履歴の保存表示が不正");
            Check(Open() && !copy.Enabled && !reveal.Enabled, "履歴のみで操作が有効");
            list.SetSelected(1, true);
            Check(!Open(), "複数選択でメニューが開いた");
            list.SetSelected(1, false);
            _ = form.Handle;
            _ = list.Handle;
            LayoutTree(form);
            var row = list.GetItemRectangle(1);
            typeof(ListBox).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list,
                [new MouseEventArgs(MouseButtons.Right, 1, row.Left + 5, row.Top + 5, 0)]);
            Equal(1, list.SelectedIndex);
            Check(Open() && copy.Enabled && reveal.Enabled, "復元した保存画像を操作できない");
            reveal.PerformClick();
            Equal("表示 " + path, calls.Single());
            Check(Open(), "再表示できない");
            File.Move(path, moved);
            history.UpdateSavedPath(path, moved);
            copy.PerformClick();
            Equal("コピー " + moved, calls[1]);
            Check(Open(), "移動後にメニューが開かない");
            list.ClearSelected();
            list.SetSelected(0, true);
            reveal.PerformClick();
            Equal(2, calls.Count);
            list.ClearSelected();
            list.SetSelected(1, true);
            Check(Open() && copy.Enabled, "移動後にパスが無効");
            File.Delete(moved);
            copy.PerformClick();
            Equal(2, calls.Count);
            Check(Open() && !copy.Enabled && !reveal.Enabled, "削除済みのファイルを操作できる");
            Check(form.Controls.Find("CopyHistoryImage", true).Single().Enabled, "画像の再コピーまで無効になった");

            bool Open()
            {
                var args = new System.ComponentModel.CancelEventArgs(true);
                typeof(ContextMenuStrip).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, [args]);
                return !args.Cancel;
            }
        }));
        Run("履歴の1件を出力画像の大きさではなく実座標で固定入力プリセットに登録する", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(120, 80);
            Rectangle actual = new(-160, -12, 100, 60);
            DateTimeOffset time = DateTimeOffset.Now;
            history.Add(image, null, time, actual);
            history.Add(image, null, time.AddSeconds(1));
            AppSettings settings = new AppSettings().EnsurePresets();
            AppSettings? saved = null;
            using var settingsForm = new SettingsForm(settings, next => { saved = next; return null; }, _ => { }, () => []);
            Guid? registered = null;
            DisplayLayout[] displays = [new("left", "左", new(-800, -100, 800, 600), 96, 96)];
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー"), () => [], (_, _) => Task.FromResult("編集"),
                registerPreset: id =>
                {
                    registered = id;
                    var entry = history.Find(id)!;
                    var preset = entry.CreateInputPreset(displays, settings.SavedRegions);
                    Equal(actual, preset.Bounds);
                    Equal(actual, RegionCoordinates.Resolve(preset, displays));
                    Equal<string?>(null, settingsForm.RegisterHistoryPreset(preset));
                    return Task.FromResult("登録完了");
                });
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            var button = (Button)form.Controls.Find("RegisterHistoryPreset", true).Single();
            list.SelectedIndex = 0;
            Check(!button.Enabled, "範囲のない旧履歴を登録できる");
            list.SetSelected(1, true);
            Check(!button.Enabled, "複数選択から登録できる");
            list.SetSelected(0, false);
            Check(button.Enabled, "実座標のある履歴を登録できない");
            RecordingClick(button);
            Equal<Guid?>(history.Entries[1].Id, registered);
            var added = saved!.SavedRegions.Single(item => !settings.SavedRegions.Any(old => old.Id == item.Id));
            Check(added.UseFixedCoordinates && !added.IsDefault && added.Mode == CaptureMode.FixedRegion, "固定位置の追加になっていない");
            Equal(settings.SavedRegions.Single(p => p.IsDefault).Id, saved.SavedRegions.Single(p => p.IsDefault).Id);
            Equal(2, history.Entries.Count);
            var second = history.Entries[1].CreateInputPreset(displays, saved.SavedRegions);
            Check(second.Name != added.Name, "繰り返し登録で名前が重複した");
        });
        Run("古い履歴のコピー・編集通知の後も前回の撮影結果は最新の撮影を表示する", () =>
        {
            var toast = new FakeCaptureToast();
            using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(), timer: new FakeFeedbackTimer());
            var settings = new AppSettings { NotificationDurationSeconds = 5 };
            Rectangle latest = new(20, 30, 40, 50), older = new(60, 70, 80, 90), next = new(10, 20, 30, 40);
            var capture = new CaptureDelivery(CaptureIntent.Screenshot, OutputDestination.File, OutputDestination.None,
                CaptureBounds: latest, CaptureDescription: "撮影A");
            feedback.Notify(capture, settings);
            foreach (var destination in new[] { OutputDestination.Clipboard, OutputDestination.ExternalApp })
            {
                foreach (bool success in new[] { true, false })
                {
                    var result = new CaptureDelivery(CaptureIntent.Screenshot, success ? destination : OutputDestination.None,
                        success ? OutputDestination.None : destination, CaptureBounds: older, IsHistoryAction: true);
                    feedback.Notify(result, settings);
                    Equal<Rectangle?>(older, toast.CaptureBounds);
                    Equal(result.Message, toast.Message);

                    feedback.HideForCapture();
                    feedback.ShowPreviousScreenshot(settings);
                    Equal<Rectangle?>(latest, toast.CaptureBounds);
                    Equal(capture.Message, toast.Message);
                }
            }
            var nextCapture = capture with { CaptureBounds = next, CaptureDescription = "撮影C" };
            feedback.Notify(nextCapture, settings);
            feedback.ShowPreviousScreenshot(settings);
            Equal<Rectangle?>(next, toast.CaptureBounds);
            Equal(nextCapture.Message, toast.Message);
        });
        Run("保留中の撮影通知が履歴の編集通知に差し替わっても前回の撮影結果を保持する", () =>
        {
            var toast = new FakeCaptureToast();
            using var feedback = new CaptureFeedback(createToast: () => toast, sound: new FakeCompletionSound(), timer: new FakeFeedbackTimer());
            var settings = new AppSettings { NotificationDurationSeconds = 5 };
            var capture = new CaptureDelivery(CaptureIntent.Screenshot, OutputDestination.File, OutputDestination.None,
                CaptureDescription: "撮影A");
            var history = new CaptureDelivery(CaptureIntent.Screenshot, OutputDestination.ExternalApp, OutputDestination.None,
                CaptureDescription: "履歴B", IsHistoryAction: true);
            feedback.RememberScreenshot(history);
            Check(!feedback.CanShowPreviousScreenshot(settings), "履歴操作だけで前回の撮影結果が作られた");

            feedback.RememberScreenshot(capture);
            feedback.RememberScreenshot(history);
            Equal(0, toast.Shows);
            feedback.ShowDelivery(history, settings);
            Equal(history.Message, toast.Message);
            feedback.ShowPreviousScreenshot(settings);
            Equal(capture.Message, toast.Message);
        });

        Run("新規履歴設定は両方OFFで既存の明示値と旧省略値を保持する", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            var fresh = store.Load(out string? warning);
            Equal<string?>(null, warning);
            Check(!fresh.KeepHistory && !fresh.PersistHistory, "新規設定で履歴がON");
            store.Save(fresh);
            Check(store.Load(out _) is { KeepHistory: false, PersistHistory: false }, "保存した新規設定が変わった");
            foreach (var (json, keep, persist) in new[]
            {
                ("""{"HistoryRetentionDays":9}""", true, false),
                ("""{"HistoryRetentionDays":9,"PersistHistory":true}""", true, true),
                ("""{"HistoryRetentionDays":9,"KeepHistory":false,"PersistHistory":false}""", false, false),
                ("""{"HistoryRetentionDays":9,"KeepHistory":true,"PersistHistory":true}""", true, true),
                ("""{"HistoryRetentionDays":9,"KeepHistory":false,"PersistHistory":true}""", false, true)
            })
            {
                File.WriteAllText(path, json);
                var loaded = store.Load(out warning);
                Equal<string?>(null, warning);
                Equal((keep, persist, 9), (loaded.KeepHistory, loaded.PersistHistory, loaded.HistoryRetentionDays));
                store.Save(loaded);
                var reopened = store.Load(out _);
                Equal((keep, persist, 9), (reopened.KeepHistory, reopened.PersistHistory, reopened.HistoryRetentionDays));
            }
        }));

        Run("履歴の期限は撮影時刻から計算し、期限後は取得できない", () =>
        {
            var clock = new HistoryClock();
            using var history = new CaptureHistory(clock: clock);
            using var image = new Bitmap(4, 4);
            history.Configure(true, 1, false);
            history.Add(image, null);
            var id = history.Entries.Single().Id;
            using var clone = history.CloneImage(id)!;
            clock.Now += TimeSpan.FromDays(1) - TimeSpan.FromTicks(1);
            Equal(id, history.Find(id)!.Id);
            clock.Now += TimeSpan.FromTicks(1);
            Equal(true, history.Prune());
            Equal(0, history.Entries.Count);
            Check(history.CloneImage(id) is null, "期限切れの履歴を取得できる");
            Equal(image.Size, clone.Size);
        });

        Run("履歴は明示設定で再起動後に復元し、期限・移動・容量・消去を保持する", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "SSCapture-History-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string original = Path.Combine(root, "保存した画像.png");
                using var image = new Bitmap(4, 4);
                image.SetPixel(0, 0, Color.Blue);
                image.Save(original, System.Drawing.Imaging.ImageFormat.Png);
                var storage = new CaptureHistoryStorage(Path.Combine(root, "history"));
                var clock = new HistoryClock();
                Guid id;
                using (var before = new CaptureHistory(capacity: 3, storage: storage, clock: clock))
                {
                    before.Add(image, original);
                    Check(!Directory.Exists(Path.Combine(root, "history")), "メモリーのみの履歴をディスクへ保存した");
                    before.Configure(true, 2, true);
                    var bounds = new Rectangle(-20, 30, 4, 4);
                    before.Add(image, original, clock.Now.AddDays(-1), bounds);
                    id = before.Entries.Last().Id;
                    before.UpdateSavedPath(original, original + ".moved");
                    before.Add(image, null, clock.Now.AddDays(-1.5));
                }
                using (var disabledAtStartup = new CaptureHistory(storage: storage, clock: clock))
                {
                    disabledAtStartup.Configure(false, 0, false, restore: true);
                    Equal(0, disabledAtStartup.Entries.Count);
                    Equal(3, storage.ReadEntries().Count);
                }
                string settingsPath = Path.Combine(root, "settings.json");
                File.WriteAllText(settingsPath, """{"PersistHistory":true,"HistoryRetentionDays":2}""");
                var settings = new SettingsStore(settingsPath).Load(out string? warning);
                Equal<string?>(null, warning);
                using (var after = new CaptureHistory(capacity: 2, storage: storage, clock: clock))
                {
                    after.Configure(settings.KeepHistory, settings.HistoryRetentionDays, settings.PersistHistory, restore: true);
                    Equal(2, after.Entries.Count);
                    Equal(new Rectangle(-20, 30, 4, 4), after.Find(id)!.CaptureBounds!.Value);
                    Equal(original + ".moved", after.Find(id)!.SavedPath);
                    using var copy = after.CloneImage(id);
                    Equal(Color.Blue.ToArgb(), copy!.GetPixel(0, 0).ToArgb());
                    Equal((true, (DateTimeOffset?)clock.Now.AddDays(1)), after.RetentionFor(after.Find(id)!));
                    using (var form = new HistoryForm(after, _ => Task.FromResult("コピー完了"), () => [], (_, _) => Task.FromResult("編集完了")))
                    {
                        var details = form.Controls.Find("HistoryDetails", true).Single();
                        Check(details.Text.Contains("履歴をディスクに保存済み") && details.Text.Contains("保持期限")
                            && details.Text.Contains(original + ".moved"), "保存状態、期限、撮影ファイルが表示されていない");
                    }
                    Equal(2, storage.ReadEntries().Count);
                    clock.Now += TimeSpan.FromDays(1);
                    Equal(true, after.Prune());
                    Equal(1, storage.ReadEntries().Count);
                    after.Configure(true, 2, false);
                    Equal(0, storage.ReadEntries().Count);
                    Equal(1, after.Entries.Count);
                    Equal(false, after.RetentionFor(after.Entries[0]).Stored);
                    after.Configure(true, 2, true);
                    after.Clear();
                    Equal(0, storage.ReadEntries().Count);
                    Check(File.Exists(original), "履歴の消去で利用者の保存済み画像を削除した");
                }
            }
            finally { Directory.Delete(root, true); }
        });

        Run("履歴から選んだアプリと撮影画像だけを編集処理に渡す", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(4, 4);
            history.Add(image, null);
            history.Add(image, null);
            var first = new ExternalApplication { Id = "first", Name = "編集 A" };
            var second = new ExternalApplication { Id = "second", Name = "編集 B" };
            ExternalApplication[] apps = [first, second];
            var sent = new List<(Guid, string)>();
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー完了"), () => apps, (id, app) =>
            {
                sent.Add((id, app)); return Task.FromResult("編集完了");
            });
            var menu = form.Controls.Find("EditHistoryImage", true).Single().ContextMenuStrip!;
            Equal(false, OpenMenu());
            Equal(2, menu.Items.Count);
            Equal(0, sent.Count);
            menu.Items["second"]!.PerformClick();
            Equal((history.Entries[0].Id, "second"), sent.Single());
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            list.ClearSelected();
            list.SelectedIndex = 1;
            menu.Items["first"]!.PerformClick();
            Equal(1, sent.Count);
            apps = [];
            Equal(true, OpenMenu());
            Equal(0, menu.Items.Count);
            Equal(1, sent.Count);

            bool OpenMenu()
            {
                var args = new System.ComponentModel.CancelEventArgs(true);
                typeof(ContextMenuStrip).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, [args]);
                return args.Cancel;
            }
        });

        Run("履歴のOCRは選択した画像だけを処理し、終了で取り消す", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(4, 4);
            history.Add(image, null);
            history.Add(image, null);
            var pending = new TaskCompletionSource<string>();
            Guid? id = null;
            bool asTable = false;
            CancellationToken token = default;
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー完了"), () => [], (_, _) => Task.FromResult("編集完了"),
                copyOcr: (entry, table, cancellation) =>
                {
                    id = entry; asTable = table; token = cancellation;
                    return pending.Task;
                });
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            list.ClearSelected(); list.SetSelected(1, true);
            var menu = form.Controls.Find("HistoryPreview", true).Single().ContextMenuStrip!;
            menu.Items["HistoryCopyTable"]!.PerformClick();
            Equal<Guid?>(history.Entries[1].Id, id);
            Check(asTable && !token.IsCancellationRequested, "表の処理に有効なトークンが渡らなかった");
            form.Dispose();
            Check(token.IsCancellationRequested, "履歴を閉じてもOCRが取り消されなかった");
            pending.SetCanceled(token);
        });

        Run("履歴画面の一覧・画像・ボタンが最小サイズで収まる", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(640, 480);
            history.Add(image, null, DateTimeOffset.Now);
            using var form = Form(history);
            form.Size = form.MinimumSize;
            _ = form.Handle;
            foreach (Control control in Descendants(form)) _ = control.Handle;
            LayoutTree(form);
            Check(form.ControlBox && !form.MinimizeBox && !form.MaximizeBox, "閉じる以外のボタンがある");
            var list = form.Controls.Find("HistoryEntries", true).Single();
            var preview = form.Controls.Find("HistoryPreview", true).Single();
            Check(list.Width >= 300 && list.Height >= 400, $"一覧の寸法不足 {list.Size}");
            Check(preview.Width >= 500 && preview.Height >= 330, $"画像領域の寸法不足 {preview.Size}");
            foreach (string name in new[] { "CopyHistoryImage", "CopyHistoryOcr", "EditHistoryImage", "RemoveHistorySelection", "ClearHistory", "CloseHistory", "HistoryDetails" })
            {
                var control = form.Controls.Find(name, true).Single();
                Check(control.Parent!.ClientRectangle.Contains(control.Bounds), name + " が親領域外");
                Check(control.Height >= 32 && control.Width >= 90, name + " が小さすぎる");
            }
            preview.Dock = DockStyle.None; preview.Size = new Size(100, 80); LayoutTree(form);
            Check(preview.Width < 500 && preview.Height < 330, "Dock切断を検出できない");
        });

        Run("空の履歴は操作不可で画像プレビューは元画像と独立", () =>
        {
            using var history = new CaptureHistory();
            using var form = Form(history);
            foreach (string name in new[] { "CopyHistoryImage", "EditHistoryImage", "RemoveHistorySelection", "ClearHistory" })
                Check(!form.Controls.Find(name, true).Single().Enabled, name + " が空履歴で有効");
            using var image = new Bitmap(4, 4);
            image.SetPixel(0, 0, Color.Red);
            history.Add(image, null);
            form.RefreshEntries();
            var preview = (PictureBox)form.Controls.Find("HistoryPreview", true).Single();
            Equal(Color.Red.ToArgb(), ((Bitmap)preview.Image!).GetPixel(0, 0).ToArgb());
            image.SetPixel(0, 0, Color.Blue);
            ((Bitmap)preview.Image).SetPixel(0, 0, Color.Green);
            using var stored = history.CloneImage(history.Entries[0].Id);
            Equal(Color.Red.ToArgb(), stored!.GetPixel(0, 0).ToArgb());
            Check(form.Controls.Find("HistoryDetails", true).Single().Text.Contains("メモリー内のみ"), "非保存が表示されない");
            form.Dispose();
            Equal(1, history.Entries.Count);
        });

        Run("履歴消去はメモリーだけを解放し保存済みファイルを残す", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "SSCapture-HistoryUi-" + Guid.NewGuid());
            Directory.CreateDirectory(root);
            string saved = Path.Combine(root, "saved-image.png");
            try
            {
                File.WriteAllText(saved, "keep-existing-file");
                using var image = new Bitmap(4, 4);
                using var history = new CaptureHistory();
                history.Add(image, saved);
                using var form = Form(history);
                Check(form.Controls.Find("HistoryDetails", true).Single().Text.Contains(saved), "保存パスが表示されない");
                typeof(HistoryForm).GetMethod("ClearHistory", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
                Equal(0, history.Entries.Count);
                Equal("keep-existing-file", File.ReadAllText(saved));
                Equal(0, ((ListBox)form.Controls.Find("HistoryEntries", true).Single()).Items.Count);
                Check(((PictureBox)form.Controls.Find("HistoryPreview", true).Single()).Image is null, "プレビューが残っている");
            }
            finally { File.Delete(saved); Directory.Delete(root); }
        });

        Run("複数選択を更新後も維持し選択した履歴だけを削除する", () => WithServiceDirectory(directory =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(4, 4);
            string saved = Path.Combine(directory, "saved.png");
            File.WriteAllText(saved, "keep");
            history.Add(image, saved);
            history.Add(image, null);
            history.Add(image, null);
            var entries = history.Entries;
            using var form = Form(history);
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            Equal(SelectionMode.MultiExtended, list.SelectionMode);
            list.SetSelected(2, true);
            form.RefreshEntries();
            Equal(2, list.SelectedItems.Count);
            Check(!form.Controls.Find("CopyHistoryImage", true).Single().Enabled && !form.Controls.Find("EditHistoryImage", true).Single().Enabled,
                "複数選択で単一画像の操作が有効");
            int calls = 0;
            WaitHistory(form.SendAsync(_ => { calls++; return Task.FromResult("処理完了"); }));
            Equal(0, calls);
            typeof(HistoryForm).GetMethod("RemoveSelected", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
            Equal(entries[1].Id, history.Entries.Single().Id);
            Check(history.CloneImage(entries[0].Id) is null && history.CloneImage(entries[2].Id) is null, "画像が解放されない");
            Equal("keep", File.ReadAllText(saved));
            Equal(1, list.Items.Count);
            Guid? selected = null;
            WaitHistory(form.SendAsync(id => { selected = id; return Task.FromResult("処理完了"); }));
            Equal<Guid?>(entries[1].Id, selected);
        }));

        Run("開いた履歴に連続撮影を追加しても選択・ドラッグID・フォーカスを切り替えない", () => WithServiceDirectory(directory =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(5, 3);
            var captureTime = DateTimeOffset.Now;
            history.Add(image, null, captureTime);
            var selected = history.Entries.Single();
            history.Add(image, null, captureTime.AddSeconds(1));
            Guid expectedDrag = history.Entries[0].Id;
            var completion = new TaskCompletionSource<string>();
            Guid? dragged = null;
            CancellationToken gesture = default;
            int activations = 0;
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー完了"), () => [], (_, _) => Task.FromResult("編集完了"),
                drag: (id, source, token) =>
                {
                    Equal("HistoryEntries", source.Name);
                    Check(source.Enabled, "一覧を無効にするとドラッグのボタン解放を受け取れない");
                    dragged = id;
                    gesture = token;
                    return completion.Task;
                });
            form.Activated += (_, _) => activations++;
            _ = form.Handle;
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            _ = list.Handle;
            LayoutTree(form);
            list.ClearSelected();
            list.SetSelected(1, true);
            Point row = list.GetItemRectangle(0).Location + new Size(12, 10);
            Point outside = new(row.X + SystemInformation.DragSize.Width, row.Y);
            MouseHistory(list, "OnMouseDown", row);
            MouseHistory(list, "OnMouseMove", row);
            Equal<Guid?>(null, dragged);

            using var router = new OutputRouter(directory, _ => Task.CompletedTask, capturedWithBounds: (bitmap, path, time, bounds) => history.Add(bitmap, path, time, bounds));
            var settings = new AppSettings { KeepHistory = true };
            RunOutputTask(async () =>
            {
                await router.ScreenshotAsync(image, OutputDestination.Clipboard, settings, capturedAt: captureTime.AddSeconds(2));
                await router.ScreenshotAsync(image, OutputDestination.Clipboard, settings, capturedAt: captureTime.AddSeconds(3));
            });
            Application.DoEvents();
            Equal(4, list.Items.Count);
            Equal(4, list.Items.Cast<object>().Distinct().Count());
            Equal(3, list.SelectedIndex);
            Equal(selected, history.Entries[list.SelectedIndex]);
            Equal(0, activations);
            Check(!form.Visible, "更新に表示・アクティブ化が伴った");

            MouseHistory(list, "OnMouseMove", outside);
            Equal<Guid?>(expectedDrag, dragged);
            history.Add(image, null, captureTime.AddSeconds(4));
            Application.DoEvents();
            Equal(5, list.Items.Count);
            Check(!gesture.IsCancellationRequested, "撮影による更新でドラッグが取り消された");
            MouseHistory(list, "OnMouseUp", outside);
            Check(gesture.IsCancellationRequested, "一覧のボタン解放でドラッグ準備が取り消されない");
            completion.SetResult("ドラッグを取り消しました。");
            Application.DoEvents();
        }));

        Run("履歴の行は通知と同じ処理で保存済み画像と未保存画像を渡せる", () => WithServiceDirectory(directory =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(5, 3);
            image.SetPixel(1, 1, Color.Magenta);
            var captureTime = DateTimeOffset.Now;
            string saved = CaptureStorage.SavePng(image, directory, captureTime, "saved.png");
            history.Add(image, saved, captureTime);
            Guid savedId = history.Entries.Single().Id;
            history.Add(image, null, captureTime.AddSeconds(1));
            var results = new List<bool>();
            Func<DataObject, DragDropEffects>? perform = null;
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー完了"), () => [], (_, _) => Task.FromResult("編集完了"),
                drag: async (id, source, token) =>
                {
                    results.Add(await NotificationFileDrag.RunHistoryAsync(source, history, id, directory,
                        () => !token.IsCancellationRequested, history.UpdateSavedPath, perform));
                    return "ドラッグ完了";
                });
            _ = form.Handle;
            var list = (ListBox)form.Controls.Find("HistoryEntries", true).Single();
            _ = list.Handle;
            LayoutTree(form);
            string copied = Path.Combine(directory, "copied.png");
            Drop(row: 1, data =>
            {
                Equal(saved, DraggedPath(data));
                File.Copy(saved, copied);
                return DragDropEffects.Copy;
            }, expected: true);
            Check(File.Exists(saved) && File.Exists(copied), "Ctrlドロップ相当で保存原本を失った");

            string moved = Path.Combine(directory, "moved.png");
            Drop(row: 1, data =>
            {
                Equal(saved, DraggedPath(data));
                File.Move(saved, moved);
                return DragDropEffects.None;
            }, expected: true);
            Check(string.Equals(moved, history.Find(savedId)?.SavedPath, StringComparison.OrdinalIgnoreCase), "保存済み画像の参照先未更新");

            foreach (var effect in new[] { DragDropEffects.Move, DragDropEffects.None })
            {
                Drop(row: 0, data =>
                {
                    string path = DraggedPath(data);
                    Equal(TemporaryHandoff.DirectoryFor(directory), Path.GetDirectoryName(path));
                    using var received = new Bitmap(path);
                    Equal(Color.Magenta.ToArgb(), received.GetPixel(1, 1).ToArgb());
                    return effect;
                }, expected: effect != DragDropEffects.None);
                Equal<string?>(null, history.Entries[0].SavedPath);
            }
            Check(File.Exists(moved), "未保存の行を渡すと別の保存画像に影響した");

            void Drop(int row, Func<DataObject, DragDropEffects> simulate, bool expected)
            {
                int count = results.Count;
                perform = simulate;
                Point start = list.GetItemRectangle(row).Location + new Size(12, 10);
                Point end = start + new Size(SystemInformation.DragSize.Width, 0);
                MouseHistory(list, "OnMouseDown", start);
                MouseHistory(list, "OnMouseMove", end);
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (results.Count == count && timeout.ElapsedMilliseconds < 3000) Application.DoEvents();
                Equal(count + 1, results.Count);
                Equal(expected, results[^1]);
                MouseHistory(list, "OnMouseUp", end);
            }
        }));

        Run("履歴プレビューのクリックではドラッグせずボタン解放で準備を取り消す", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(4, 4);
            history.Add(image, null);
            int drags = 0;
            CancellationToken gesture = default;
            var completion = new TaskCompletionSource<string>();
            using var form = new HistoryForm(history, _ => Task.FromResult("コピー完了"), () => [], (_, _) => Task.FromResult("編集完了"),
                drag: (id, source, token) =>
                {
                    Equal(history.Entries.Single().Id, id);
                    Equal("HistoryPreview", source.Name);
                    drags++;
                    gesture = token;
                    return completion.Task;
                });
            var preview = form.Controls.Find("HistoryPreview", true).Single();
            Mouse("OnMouseDown", 10); Mouse("OnMouseUp", 10); Equal(0, drags);
            Mouse("OnMouseDown", 10); Mouse("OnMouseMove", 10); Equal(0, drags);
            Mouse("OnMouseMove", 10 + SystemInformation.DragSize.Width);
            Mouse("OnMouseMove", 20 + SystemInformation.DragSize.Width);
            Equal(1, drags);
            Check(!gesture.IsCancellationRequested, "ドラッグ開始時点で取り消された");
            Check(!form.Controls.Find("RemoveHistorySelection", true).Single().Enabled, "ドラッグ中に履歴を削除できる");
            Mouse("OnMouseUp", 10);
            Check(gesture.IsCancellationRequested, "マウスを離しても準備が取り消されない");
            completion.SetResult("ドラッグを取り消しました。");

            void Mouse(string method, int x) => typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(preview, [new MouseEventArgs(MouseButtons.Left, 1, x, 10, 0)]);
        });

        Run("履歴からの送信中は二重実行と消去を拒否し完了結果を表示", () =>
        {
            using var history = new CaptureHistory();
            using var image = new Bitmap(4, 4);
            history.Add(image, null);
            using var form = Form(history);
            int calls = 0;
            var completion = new TaskCompletionSource<string>();
            Task<string> Send(Guid id) { Equal(history.Entries[0].Id, id); calls++; return completion.Task; }
            Task first = SendHistory(form, Send);
            Check(!form.Controls.Find("CopyHistoryImage", true).Single().Enabled, "処理中もコピー可能");
            Check(!form.Controls.Find("EditHistoryImage", true).Single().Enabled, "処理中も外部送信可能");
            SendHistory(form, Send).GetAwaiter().GetResult();
            typeof(HistoryForm).GetMethod("ClearHistory", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
            Equal(1, calls); Equal(1, history.Entries.Count);
            form.RefreshEntries();
            completion.SetResult("再コピーしました。");
            WaitHistory(first);
            Equal("再コピーしました。", form.Controls.Find("HistoryStatus", true).Single().Text);
            Check(form.Controls.Find("CopyHistoryImage", true).Single().Enabled, "完了後も操作不可");
        });

        Run("解放された履歴と送信エラーは自作ステータスで扱う", () =>
        {
            using var history = new CaptureHistory(capacity: 1);
            using var image = new Bitmap(4, 4);
            history.Add(image, null);
            using var form = Form(history);
            history.Add(image, null);
            int calls = 0;
            SendHistory(form, _ => { calls++; return Task.FromResult("送信"); }).GetAwaiter().GetResult();
            Equal(0, calls);
            Check(form.Controls.Find("HistoryStatus", true).Single().Text.Contains("解放"), "失効が表示されない");
            SendHistory(form, _ => Task.FromException<string>(new IOException("送信できません"))).GetAwaiter().GetResult();
            Equal("送信できません", form.Controls.Find("HistoryStatus", true).Single().Text);
            Check(form.Controls.Find("CopyHistoryImage", true).Single().Enabled, "エラー後も操作不可");
        });

        foreach (int bits in new[] { 8, 4 })
        {
            Run($"履歴の{bits}ビットPNGとDIBは別画像コピー後もメモリーと再読込でパレット・画素を保持", () => WithServiceDirectory(directory =>
            {
                int colorCount = 1 << bits;
                using var source = new Bitmap(colorCount + 1, 2);
                for (int y = 0; y < source.Height; y++)
                    for (int x = 0; x < source.Width; x++)
                    {
                        int index = (x + y) % colorCount;
                        source.SetPixel(x, y, index == 0 ? Color.Transparent : Color.FromArgb(index, 65, 193));
                    }
                using var other = new Bitmap(3, 2);
                var depth = bits == 8 ? ScreenshotColorDepth.Indexed8 : ScreenshotColorDepth.Indexed4;
                var storage = new CaptureHistoryStorage(Path.Combine(directory, "history"));
                Guid id;
                (byte[] Png, byte[] Dib)? clipboard = null;
                using (var history = new CaptureHistory(storage: storage))
                {
                    history.Configure(true, 0, true);
                    using var router = new OutputRouter(directory, Publish, capturedWithBounds: (image, path, time, bounds) => history.Add(image, path, time, bounds));
                    var settings = new AppSettings { KeepHistory = true, ScreenshotColorDepth = depth };
                    RunOutputTask(() => router.ScreenshotAsync(source, OutputDestination.Clipboard, settings));
                    id = history.Entries.Single().Id;
                    Check(clipboard.HasValue, "撮影コピーにパレット形式がない");
                    Recopy(history, "メモリー");
                }
                using var reopened = new CaptureHistory(storage: storage);
                reopened.Configure(true, 0, true, restore: true);
                Equal(id, reopened.Entries.Single().Id);
                Recopy(reopened, "再読込");

                Task Publish(Bitmap image) => ClipboardWriter.WithImageDataAsync(image, data =>
                {
                    clipboard = data.TryGetData<MemoryStream>("PNG", out var png) && data.TryGetData<MemoryStream>(DataFormats.Dib, out var dib)
                        ? (png.ToArray(), dib.ToArray()) : null;
                    return Task.CompletedTask;
                });

                void Recopy(CaptureHistory history, string stage)
                {
                    WaitHistory(Publish(other));
                    Check(!clipboard.HasValue, "別画像に前のPNGまたはDIBが残っている");
                    async Task<string> Copy(Guid entry)
                    {
                        Equal(id, entry);
                        using var image = history.CloneImage(entry)!;
                        Equal(bits == 8 ? PixelFormat.Format8bppIndexed : PixelFormat.Format4bppIndexed, image.PixelFormat);
                        await Publish(image);
                        return "コピー完了";
                    }
                    using var form = new HistoryForm(history, Copy, () => [], (_, _) => Task.FromResult("編集完了"));
                    // 再コピーボタンと同じ選択・実行経路を通す。
                    WaitHistory(SendHistory(form, Copy));
                    string status = form.Controls.Find("HistoryStatus", true).Single().Text;
                    Check(status == "コピー完了", stage + "の再コピー失敗: " + status);
                    var (png, dib) = clipboard ?? throw new InvalidOperationException(stage + "の再コピーにPNGまたはDIBがない");
                    Equal((byte)bits, png[24]);
                    Equal((byte)3, png[25]);
                    Equal((short)bits, BitConverter.ToInt16(dib, 14));
                    using var pngStream = new MemoryStream(png);
                    using var decodedPng = new Bitmap(pngStream);
                    AssertPixels(decodedPng);
                    int dibHeader = BitConverter.ToInt32(dib, 0);
                    using var encoded = new MemoryStream();
                    using (var writer = new BinaryWriter(encoded, System.Text.Encoding.UTF8, leaveOpen: true))
                    {
                        writer.Write((ushort)0x4d42); writer.Write(14 + dib.Length); writer.Write(0);
                        writer.Write(14 + dibHeader + colorCount * 4); writer.Write(dib);
                    }
                    encoded.Position = 0;
                    using var decodedDib = new Bitmap(encoded);
                    AssertPixels(decodedDib);
                    Check(decodedPng.Palette.Entries.Select(color => color.ToArgb())
                        .SequenceEqual(decodedDib.Palette.Entries.Select(color => color.ToArgb())), "PNGとDIBのパレットが一致しない");
                }

                void AssertPixels(Bitmap decoded)
                {
                    Equal(bits == 8 ? PixelFormat.Format8bppIndexed : PixelFormat.Format4bppIndexed, decoded.PixelFormat);
                    Equal(colorCount, decoded.Palette.Entries.Length);
                    Equal(source.Size, decoded.Size);
                    for (int y = 0; y < source.Height; y++)
                        for (int x = 0; x < source.Width; x++)
                        {
                            var original = source.GetPixel(x, y);
                            Equal((original.A == 0 ? Color.White : original).ToArgb(), decoded.GetPixel(x, y).ToArgb());
                        }
                }
            }));
        }

        static HistoryForm Form(CaptureHistory history) => new(history, _ => Task.FromResult("コピー完了"), () => [],
            (_, _) => Task.FromResult("編集完了"), copyOcr: (_, _, _) => Task.FromResult("OCRコピー完了"));
    }

    private static void MouseHistory(Control control, string method, Point point) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);

    private sealed class HistoryClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static Task SendHistory(HistoryForm form, Func<Guid, Task<string>> action) => (Task)typeof(HistoryForm)
        .GetMethod("SendAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [action])!;

    private static void WaitHistory(Task task)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && timeout.ElapsedMilliseconds < 3000) Application.DoEvents();
        Check(task.IsCompleted, "履歴操作の完了がタイムアウト");
        task.GetAwaiter().GetResult();
    }
}

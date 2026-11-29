using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void AllSettingsResetTests()
    {
        Run("設定フォルダは起動時に指定された設定ファイルの親を使う", () => WithServiceDirectory(directory =>
        {
            string data = Path.Combine(directory, "data");
            string alternate = Path.Combine(directory, "隔離設定");
            var standardStore = new SettingsStore(Path.Combine(data, "settings.json"));
            var alternateStore = new SettingsStore(Path.Combine(alternate, "settings.json"));
            Equal(data, standardStore.DirectoryPath);
            Equal(alternate, alternateStore.DirectoryPath);
        }));

        Run("新規設定の矩形ガイド線はONで既存のOFFと旧設定の省略は保持する", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            Check(store.Load(out _).ShowCrosshairGuide, "新規設定のガイド線がOFF");
            File.WriteAllText(path, """{"SchemaVersion":3}""");
            Check(!store.Load(out _).ShowCrosshairGuide, "旧設定の省略時のOFFを変更した");
            store.Save(new AppSettings { ShowCrosshairGuide = false }.ApplyDefaults());
            Check(!store.Load(out _).ShowCrosshairGuide, "明示OFFを変更した");
        }));

        Run("全設定初期化は確認を取り消せる", () =>
        {
            int resets = 0;
            using var form = new SettingsForm(new AppSettings(), _ => throw new InvalidOperationException("通常の履歴消去経路を使用"),
                _ => { }, resetAllSettings: () => { resets++; return Task.FromResult<string?>(null); });
            var button = (Button)form.Controls.Find("ResetAllSettings", true).Single();
            Check(button.Enabled && button.Text.Contains("すべて", StringComparison.Ordinal), "全設定初期化の入口がない");
            form.ResetAllAsync(() => false).GetAwaiter().GetResult();
            Equal(0, resets);
            form.ResetAllAsync(() => true).GetAwaiter().GetResult();
            Equal(1, resets);
        });

        Run("全設定初期化は単体予約だけを解除し既存の撮影ファイル・保存済み履歴を保つ", () =>
            WithServiceDirectory(directory =>
            {
                foreach (var state in new[] { new StartupRegistrationState(true, true, "単体"), new(true, false, "本体経由"), new(false, true, "未登録") })
                {
                    string path = Path.Combine(directory, "settings.json");
                    var store = new SettingsStore(path, _ => "検証用のPNG関連付け");
                    var defaults = new AppSettings().ApplyDefaults();
                    var custom = SavedRegion.FromSettings("初期化前の範囲", defaults);
                    store.Save(defaults with { SavedRegions = [..defaults.SavedRegions, custom], GridStepPixels = 37,
                        ShowCrosshairGuide = false, KeepHistory = true, PersistHistory = true, RunAsAdministrator = true });
                    string photo = Path.Combine(directory, "capture.png");
                    var photoBytes = new byte[] { 1, 3, 5 };
                    File.WriteAllBytes(photo, photoBytes);
                    var storage = new CaptureHistoryStorage(Path.Combine(directory, "history"));
                    using var bitmap = new Bitmap(5, 4);
                    Guid oldId;
                    using (var history = new CaptureHistory(storage: storage))
                    {
                        history.Configure(true, 0, true);
                        history.Add(bitmap, photo);
                        oldId = history.Entries.First().Id;
                    }
                    var startup = new ResetStartup(state);
                    int restarts = 0;
                    Equal<string?>(null, AllSettingsReset.ApplyAsync(store, startup, () => { restarts++; return null; }).GetAwaiter().GetResult());
                    Equal(1, restarts);
                    Equal(state.Enabled && state.CanChange ? "False" : "", string.Join(',', startup.Writes));
                    Equal(state.Enabled && !state.CanChange, startup.State.Enabled);
                    var actual = store.Load(out _);
                    Check(actual is { ShowCrosshairGuide: true, GridStepPixels: 20, KeepHistory: false, PersistHistory: false, RunAsAdministrator: false },
                        "全設定の初期値が正しく保存されない");
                    Check(actual.SavedRegions.All(region => region.Id != custom.Id), "自作プリセットが復元された");
                    Equal(1, actual.ImageEditors.Count(app => app.Launch == ExternalApplicationLaunch.SnippingToolPng));
                    Equal(PresetSettings.PaintKey, actual.ImageEditors.Single(app => app.Id == actual.SelectedImageEditorId).BuiltInKey);
                    Check(File.ReadAllBytes(photo).SequenceEqual(photoBytes), "撮影ファイルが変更された");
                    using var restarted = new CaptureHistory(storage: storage);
                    restarted.Configure(actual.KeepHistory, 0, actual.PersistHistory, restore: true);
                    Equal(0, restarted.Entries.Count);
                    restarted.Configure(true, 0, true);
                    Check(restarted.Entries.Any(entry => entry.Id == oldId), "保持を有効に戻しても初期化前の保存済み履歴を再利用できない");
                }
            }));

        Run("全設定初期化は設定保存・予約解除・再起動のエラーで成功扱いせず復旧する", () => WithServiceDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new SettingsStore(path);
            store.Save(new AppSettings { GridStepPixels = 44, ShowCrosshairGuide = false }.ApplyDefaults());
            byte[] original = File.ReadAllBytes(path);
            var startup = new ResetStartup(new(true, true, "単体"));
            using (File.OpenRead(path))
            {
                var error = AllSettingsReset.ApplyAsync(store, startup, NeverRestart).GetAwaiter().GetResult();
                Check(error?.Contains("保存", StringComparison.Ordinal) == true, "保存失敗を表示しない");
            }
            Equal(0, startup.Writes.Count);
            startup.RejectDisable = true;
            Check(AllSettingsReset.ApplyAsync(store, startup, NeverRestart).GetAwaiter().GetResult() is not null, "解除失敗が成功扱い");
            Check(original.SequenceEqual(File.ReadAllBytes(path)), "解除失敗で元の設定を書き戻さない");
            Equal("False", string.Join(',', startup.Writes));
            startup.Writes.Clear();
            startup.RejectDisable = false;
            var restartFailure = AllSettingsReset.ApplyAsync(store, startup, () => "起動不可").GetAwaiter().GetResult();
            Check(restartFailure?.Contains("起動不可", StringComparison.Ordinal) == true, "再起動失敗が消えた");
            Check(original.SequenceEqual(File.ReadAllBytes(path)), "再起動失敗時に原本を復元しない");
            Check(startup.State.Enabled, "元の単体予約を復元しない");
            Equal("False,True", string.Join(',', startup.Writes));

            static string? NeverRestart() => throw new InvalidOperationException("失敗時に再起動した");
        }));
    }

    private sealed class ResetStartup(StartupRegistrationState state) : IStartupRegistration
    {
        internal StartupRegistrationState State { get; private set; } = state;
        internal List<bool> Writes { get; } = [];
        internal bool RejectDisable { get; set; }
        public Task<StartupRegistrationState> ReadAsync() => Task.FromResult(State);
        public Task<string?> SetAsync(bool enabled)
        {
            Writes.Add(enabled);
            if (!enabled && RejectDisable) return Task.FromResult<string?>("解除できません");
            State = State with { Enabled = enabled };
            return Task.FromResult<string?>(null);
        }
    }
}

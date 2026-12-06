using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

internal static partial class Program
{
    private static void HotkeyBridgeTests()
    {
        Run("管理者用撮影キー補助は既定の撮影キーだけを順序を保って受け渡す", () =>
        {
            var settings = new AppSettings().ApplyDefaults();
            var allowed = HotkeyBinding.ReadAssignments(settings).Select(item => item.Binding).Where(HotkeyBridgeProtocol.Supports).ToArray();
            Check(allowed.Contains(HotkeyBinding.Parse("Win+Shift+S")!.Value), "通常撮影キーが許可されていない");
            var printScreen = HotkeyBinding.Parse("PrintScreen")!.Value;
            Check(!allowed.Contains(printScreen), "未割り当てのPrintScreenが渡る");
            Check(HotkeyBridgeProtocol.Supports(printScreen), "手動で割り当てたPrintScreenを渡せない");
            Check(!HotkeyBridgeProtocol.Supports(HotkeyBinding.Parse("S")!.Value), "単独文字キーが渡る");
            Check(!HotkeyBridgeProtocol.Supports(HotkeyBinding.Parse("Ctrl+C")!.Value), "無関係なキーが渡る");
            using var stream = new MemoryStream();
            HotkeyBridgeProtocol.SendBindingsAsync(stream, allowed, CancellationToken.None).GetAwaiter().GetResult();
            Equal(5L + 2L * allowed.Length, stream.Length);
            stream.Position = 0;
            var (received, remote) = HotkeyBridgeProtocol.ReadConfigurationAsync(stream, CancellationToken.None).GetAwaiter().GetResult();
            Check(allowed.SequenceEqual(received), "撮影操作の割り当て順が変わった");
            Equal(0, remote.Length);
        });

        Run("管理者用撮影キー補助は不正キー・重複・切れた要求を拒否する", () =>
        {
            ReadFails([(byte)'S', (byte)'C', (byte)'H', (byte)'1', 1, (byte)'S', 0]);
            ReadFails([(byte)'S', (byte)'C', (byte)'H', (byte)'1', 2, (byte)'S', 9, (byte)'S', 9]);
            ReadFails([(byte)'S', (byte)'C', (byte)'H', (byte)'1', 1, (byte)'S']);
            ReadFails([(byte)'S', (byte)'C', (byte)'H', (byte)'1', 255]);

            static void ReadFails(byte[] bytes)
            {
                using var stream = new MemoryStream(bytes);
                try { _ = HotkeyBridgeProtocol.ReadConfigurationAsync(stream, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (IOException) { return; }
                throw new InvalidOperationException("不正な補助の要求を受理した。");
            }
        });

        Run("リモート対象リストは実行ファイル名だけを扱い大小文字を区別しない", () =>
        {
            var settings = new AppSettings();
            Equal(false, settings.PassHotkeysToRemoteApps);
            Equal("mstsc.exe", settings.RemoteHotkeyApplicationNames.Single());
            string[] names = RemoteHotkeyPassthrough.ReadApplications([" mstsc.exe ", "", "リモート.exe", "Client.App.EXE"]);
            var selector = new RemoteHotkeyPassthrough(names);
            Check(selector.MatchesExecutable(@"C:\Windows\System32\MSTSC.EXE") && selector.MatchesExecutable(@"C:\Remote\client.app.exe"),
                "複数の実行ファイル名に一致しない");
            Check(!selector.MatchesExecutable(@"C:\Remote\not-mstsc.exe") && !selector.MatchesExecutable(null), "無関係な名前に一致");
            foreach (string[] invalid in new[] { new[] { "Client", "mstsc.exe" }, ["a.exe", "A.EXE"], [@"C:\remote.exe"],
                Enumerable.Range(0, 129).Select(i => $"test-{i}.exe").ToArray() })
            {
                try { _ = RemoteHotkeyPassthrough.ReadApplications(invalid); }
                catch (ArgumentException) { continue; }
                throw new InvalidOperationException("不正な実行ファイル名を受理した。");
            }
            Equal(Environment.ProcessPath, HotkeyBridgeProcess.ReadExecutablePath(Environment.ProcessId));
        });

        Run("前面リモートアプリでは押下・リピート・解放を通過させ、フォーカス復帰後の新しい押下で撮影する", () =>
        {
            var state = new HotkeyState(KeyboardModifiers.LeftWindows | KeyboardModifiers.LeftShift);
            bool remote = true;
            int probes = 0;
            bool Foreground() { probes++; return remote; }
            Equal(default, state.Process('A', true, true, passToForeground: Foreground));
            Equal(default, state.Process('S', true, true, passToForeground: Foreground));
            remote = false;
            Equal(default, state.Process('S', true, true, passToForeground: Foreground));
            Equal(default, state.Process('S', false, true, passToForeground: Foreground));
            Equal(1, probes);
            Check(state.Process('S', true, true, passToForeground: Foreground) is { Capture: true, Suppress: true }, "通常撮影が復帰しない");
            remote = true;
            Check(state.Process('S', false, true, passToForeground: Foreground) is { Capture: false, Suppress: true }, "捕捉した押下の解放が通過");
            Equal(2, probes);
            var print = new HotkeyState([new(new(0x2C, HotkeyModifiers.None), CaptureIntent.Screenshot)]);
            Equal(default, print.Process(0x2C, false, true, passToForeground: Foreground));
        });

        Run("補助の設定は複数の実行ファイル名も受け渡すが不正な名前と過大な要求を拒否する", () =>
        {
            HotkeyBinding[] bindings = [HotkeyBinding.Parse("Win+Shift+S")!.Value];
            using var stream = new MemoryStream();
            string[] names = ["mstsc.exe", "リモート.exe"];
            HotkeyBridgeProtocol.SendBindingsAsync(stream, bindings, CancellationToken.None,
                [new string(' ', 1200) + names[0], names[1]]).GetAwaiter().GetResult();
            byte[] bytes = stream.ToArray();
            Check(bytes.AsSpan(0, 4).SequenceEqual("SCH2"u8), "旧補助が変更後の要求を誤って受理しうる");
            stream.Position = 0;
            var received = HotkeyBridgeProtocol.ReadConfigurationAsync(stream, CancellationToken.None).GetAwaiter().GetResult();
            Check(received.Bindings.SequenceEqual(bindings) && received.RemoteApplications.SequenceEqual(names), "補助の設定が変わった");
            foreach (byte[] invalid in new[] { bytes[..^1], [.. bytes[..7], 129], [.. bytes[..7], 1, 1, 0, (byte)'a'] })
            {
                using var corrupt = new MemoryStream(invalid);
                try { _ = HotkeyBridgeProtocol.ReadConfigurationAsync(corrupt, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (IOException) { continue; }
                throw new InvalidOperationException("補助が不正なアプリ設定を受理した。");
            }
        });

        Run("リモート接続のキー設定は検証後に複数のアプリを保存し、再読込と初期化ができる", () => WithSettingsDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "{}");
            var store = new SettingsStore(path);
            var settings = store.Load(out _);
            int saves = 0;
            using var form = new RemoteHotkeyForm(settings, (enabled, names) =>
            {
                store.Save(settings with { PassHotkeysToRemoteApps = enabled, RemoteHotkeyApplicationNames = names });
                saves++;
                return null;
            });
            var check = (CheckBox)form.Controls.Find("PassHotkeysToRemoteApps", true).Single();
            var names = (TextBox)form.Controls.Find("RemoteHotkeyApplicationNames", true).Single();
            Check(!check.Checked && names.Text.Trim() == "mstsc.exe", "旧設定の初期値が異なる");
            Check(names.Multiline && names.AcceptsReturn, "複数行の入力中にEnterで改行できない");
            check.Checked = true;
            names.Lines = ["mstsc.exe", "MSTSC.EXE"];
            ConsolidationClick(form, "ApplyRemoteHotkeySettings");
            Equal(0, saves);
            Check(form.Controls.Find("RemoteHotkeyError", true).Single().Text.Contains("重複"), "警告が表示されない");
            names.Lines = ["mstsc.exe", "ExampleRdp.exe", "リモート.exe"];
            ConsolidationClick(form, "ApplyRemoteHotkeySettings");
            Equal(1, saves);
            var restored = store.Load(out var error);
            Equal<string?>(null, error);
            Check(restored.PassHotkeysToRemoteApps && restored.RemoteHotkeyApplicationNames.SequenceEqual(names.Lines), "設定を再読込できない");
            using var reopened = new RemoteHotkeyForm(restored, (_, _) => throw new InvalidOperationException("無断で保存した"));
            ConsolidationClick(reopened, "ResetRemoteHotkeySettings");
            Check(!((CheckBox)reopened.Controls.Find("PassHotkeysToRemoteApps", true).Single()).Checked, "初期化がOFFにならない");
            ConsolidationClick(reopened, "CancelRemoteHotkeySettings");
            Check(store.Load(out _).PassHotkeysToRemoteApps, "取消前の下書きを保存した");
        }));

        Run("管理者用補助の接続中も同じ文字の別キーは従来どおりに撮影できる", () =>
        {
            var bridge = HotkeyBinding.Parse("Win+Shift+S")!.Value;
            var local = HotkeyBinding.Parse("Ctrl+S")!.Value;
            var state = new HotkeyState([new(bridge, CaptureIntent.Screenshot), new(local, CaptureIntent.Recording)],
                KeyboardModifiers.LeftWindows | KeyboardModifiers.LeftShift);
            HashSet<HotkeyBinding> active = [bridge];
            Equal(false, state.Process('S', true, enabled: true, active).Capture);
            Equal(false, state.Process('S', false, enabled: true, active).Suppress);
            state.SynchronizeModifiers(KeyboardModifiers.LeftControl);
            Equal(CaptureIntent.Recording, state.Process('S', true, enabled: true, active).Intent);
            state.Process('S', false, enabled: true, active);
            state.SynchronizeModifiers(KeyboardModifiers.LeftWindows | KeyboardModifiers.LeftShift);
            Equal(true, state.Process('S', true, enabled: true).Capture);
        });
    }
}

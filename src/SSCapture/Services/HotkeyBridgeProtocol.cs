using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace SSCapture.Services;

internal static class HotkeyBridgeProtocol
{
    internal const byte Ready = 0x52;
    internal const byte Activate = 0x41;
    internal const string Executable = "SSCapture.HotkeyBridge.exe";
    internal static string InstalledPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "KotorinToys", "SSCaptureHotkeyBridge", Executable);

    // The elevated process accepts only these capture chords. Arbitrary keys and
    // presets, paths and commands stay in the desktop process. The opt-out
    // accepts only executable basenames, used for comparison in the hook.
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private const HotkeyModifiers WinShift = HotkeyModifiers.Windows | HotkeyModifiers.Shift;
    private static readonly HashSet<HotkeyBinding> allowed = new[]
    {
        new HotkeyBinding(0x2C, HotkeyModifiers.None),
        new HotkeyBinding('S', HotkeyModifiers.Windows | HotkeyModifiers.Control | HotkeyModifiers.Alt),
        new HotkeyBinding('S', WinShift | HotkeyModifiers.Control)
    }.Concat("SRQTL0123456789".Select(key => new HotkeyBinding(key, WinShift))).ToHashSet();

    internal static bool Supports(HotkeyBinding binding) => allowed.Contains(binding);
    internal static string PipeName(int session, SecurityIdentifier user) => $"KotorinToys.SSCapture.Hotkeys.v1.{session}.{user.Value}";
    internal static string CurrentPipeName
    {
        get
        {
            using var process = Process.GetCurrentProcess();
            using var identity = WindowsIdentity.GetCurrent();
            return PipeName(process.SessionId, identity.User!);
        }
    }

    internal static async Task SendBindingsAsync(Stream pipe, IReadOnlyList<HotkeyBinding> bindings, CancellationToken token,
        string[]? remoteApplications = null)
    {
        Validate(bindings);
        byte[] bytes = new byte[5 + bindings.Count * 2];
        string[] targets = remoteApplications is { Length: > 0 } ? ValidateRemoteApplications(remoteApplications) : [];
        bool includeRemote = targets.Length > 0;
        (includeRemote ? "SCH2"u8 : "SCH1"u8).CopyTo(bytes);
        bytes[4] = (byte)bindings.Count;
        for (int index = 0; index < bindings.Count; index++)
        {
            bytes[5 + index * 2] = (byte)bindings[index].VirtualKey;
            bytes[6 + index * 2] = (byte)bindings[index].Modifiers;
        }
        await pipe.WriteAsync(bytes, token);
        if (!includeRemote) return;
        bytes = new byte[2 + StrictUtf8.GetMaxByteCount(RemoteHotkeyPassthrough.MaximumNameLength)];
        await pipe.WriteAsync(new[] { (byte)targets.Length }, token);
        foreach (string name in targets)
        {
            int length;
            try { length = StrictUtf8.GetBytes(name, bytes.AsSpan(2)); }
            catch (EncoderFallbackException ex) { throw new IOException("撮影キー補助の実行ファイル名が不正です。", ex); }
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)length);
            await pipe.WriteAsync(bytes.AsMemory(0, length + 2), token);
        }
    }

    internal static async Task<(HotkeyBinding[] Bindings, string[] RemoteApplications)> ReadConfigurationAsync(Stream pipe, CancellationToken token)
    {
        byte[] header = new byte[5];
        await pipe.ReadExactlyAsync(header, token);
        int count = header[4];
        bool includeRemote = header.AsSpan(0, 4).SequenceEqual("SCH2"u8);
        if ((!includeRemote && !header.AsSpan(0, 4).SequenceEqual("SCH1"u8)) || count == 0 || count > allowed.Count)
            throw new IOException("撮影キー補助の設定形式が一致しません。");
        byte[] bytes = new byte[count * 2];
        await pipe.ReadExactlyAsync(bytes, token);
        var bindings = new HotkeyBinding[count];
        for (int index = 0; index < count; index++)
            bindings[index] = new(bytes[index * 2], (HotkeyModifiers)bytes[index * 2 + 1]);
        Validate(bindings);
        if (!includeRemote) return (bindings, []);

        int applicationCount = await ReadByteAsync(pipe, token);
        if (applicationCount is 0 or > RemoteHotkeyPassthrough.MaximumApplications)
            throw new IOException("撮影キー補助の対象アプリ件数が不正です。");
        var remoteApplications = new string[applicationCount];
        var buffer = new byte[StrictUtf8.GetMaxByteCount(RemoteHotkeyPassthrough.MaximumNameLength)];
        for (int index = 0; index < applicationCount; index++)
        {
            await pipe.ReadExactlyAsync(buffer.AsMemory(0, 2), token);
            int length = BinaryPrimitives.ReadUInt16LittleEndian(buffer);
            if (length == 0 || length > buffer.Length) throw new IOException("撮影キー補助の実行ファイル名が不正です。");
            await pipe.ReadExactlyAsync(buffer.AsMemory(0, length), token);
            try { remoteApplications[index] = StrictUtf8.GetString(buffer, 0, length); }
            catch (DecoderFallbackException ex) { throw new IOException("撮影キー補助の実行ファイル名が不正です。", ex); }
        }
        return (bindings, ValidateRemoteApplications(remoteApplications));
    }

    internal static async Task<byte> ReadByteAsync(Stream pipe, CancellationToken token)
    {
        byte[] bytes = new byte[1];
        await pipe.ReadExactlyAsync(bytes, token);
        return bytes[0];
    }

    private static void Validate(IReadOnlyList<HotkeyBinding> bindings)
    {
        if (bindings.Count == 0 || bindings.Count > allowed.Count || bindings.Distinct().Count() != bindings.Count || bindings.Any(binding => !Supports(binding)))
            throw new IOException("撮影キー補助で許可されていないキー登録です。");
    }

    private static string[] ValidateRemoteApplications(string[] names)
    {
        try { return RemoteHotkeyPassthrough.ValidateApplications(names); }
        catch (ArgumentException ex) { throw new IOException("撮影キー補助の対象アプリ設定が不正です。", ex); }
    }
}

using System.Security;
using System.Text;
using Microsoft.Win32;
using SSCapture.Capture;

namespace SSCapture.Services;

internal sealed record ActiveCaptureMonitor(int Number, string DeviceName, string ModelName, Rectangle Bounds,
    bool IsPrimary, string? HardwareId = null, string? InstanceId = null)
{
    internal CaptureWindowName NamingWindow => new(ModelName, null);
    internal string Summary => $"画面{Number} · {ModelName} · {Bounds.Width}×{Bounds.Height} · {(IsPrimary ? "主画面" : "副画面")}";
    internal bool HasHardwareIdentity => HardwareId is not null && InstanceId is not null;
}

internal sealed record MonitorCaptureTarget(int? Number, string? HardwareId = null, string? InstanceId = null)
{
    internal const string ModeLabel = "モニター全体";
    internal const string StandardFileNamePattern = "{yyyymmdd}_{hhmmss}_{apptitle}.{ext}";

    internal void Validate()
    {
        if (Number is { } number ? number < 1 || HardwareId is not null || InstanceId is not null
            : !ValidDeviceId(HardwareId) || !ValidDeviceId(InstanceId))
            throw new ArgumentException("対象モニターの番号、またはHWIDとデバイスインスタンスIDを登録してください。");
    }

    private static bool ValidDeviceId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 512 && !value.Any(char.IsControl);

    internal ActiveCaptureMonitor Resolve(IReadOnlyList<ActiveCaptureMonitor> displays)
    {
        Validate();
        var matches = displays.Where(display => Number is int number ? display.Number == number :
            StringComparer.OrdinalIgnoreCase.Equals(display.HardwareId, HardwareId) &&
            StringComparer.OrdinalIgnoreCase.Equals(display.InstanceId, InstanceId)).Take(2).ToArray();
        if (matches.Length == 1) return matches[0];
        string target = Number is int id ? $"画面{id}" : HardwareId!;
        throw new InvalidOperationException($"対象モニター（{target}）の接続を一意に確認できません。「入力プリセット」の対象モニターを確認してください。");
    }

    internal static ActiveCaptureMonitor ResolveOriginal(ActiveCaptureMonitor original, IReadOnlyList<ActiveCaptureMonitor> displays)
    {
        if (original.HasHardwareIdentity)
            return new MonitorCaptureTarget(null, original.HardwareId, original.InstanceId).Resolve(displays);
        var matches = displays.Where(display => original.InstanceId is { } instanceId
            ? StringComparer.OrdinalIgnoreCase.Equals(display.InstanceId, instanceId)
            : display.InstanceId is null && StringComparer.OrdinalIgnoreCase.Equals(display.DeviceName, original.DeviceName))
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0]
            : throw new InvalidOperationException("撮影したモニターの接続を確認できません。対象を選び直してください。");
    }

    internal static IReadOnlyList<ActiveCaptureMonitor> ReadDisplays() => InstantCapture.ReadDisplays()
        .Select((display, index) => ReadDisplay(index + 1, display)).ToArray();

    private static ActiveCaptureMonitor ReadDisplay(int number, DisplayTarget display)
    {
        string fallback = $"画面{number}";
        string? instanceId = ParseInstanceId(RegionCoordinates.ReadMonitorInterface(display.DeviceName));
        string? hardwareId = null;
        string? modelName = null;
        if (instanceId is not null)
        {
            try
            {
                using var device = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instanceId);
                hardwareId = (device?.GetValue("HardwareID") as string[])?.FirstOrDefault(ValidDeviceId);
                using var parameters = device?.OpenSubKey("Device Parameters");
                using var overrides = parameters?.OpenSubKey("EDID_OVERRIDE");
                modelName = ReadEdidName(overrides?.GetValue("0") as byte[] ?? parameters?.GetValue("EDID") as byte[]);
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
            {
                // 番号指定は、デバイス詳細の読み取り権限がない場合も使える。
            }
        }
        return new(number, display.DeviceName, modelName ?? fallback, display.Bounds, display.IsPrimary, hardwareId, instanceId);
    }

    internal static string? ParseInstanceId(string? interfaceName)
    {
        if (interfaceName is null || !interfaceName.StartsWith(@"\\?\", StringComparison.Ordinal)) return null;
        var fields = interfaceName[4..].Split('#');
        return fields.Length == 4 && fields[0].Equals("DISPLAY", StringComparison.OrdinalIgnoreCase)
            && fields.Skip(1).Take(2).All(field => ValidDeviceId(field) && !field.Contains('\\'))
            && Guid.TryParse(fields[3], out _)
            ? string.Join('\\', fields.Take(3)) : null;
    }

    internal static string? ReadEdidName(byte[]? edid)
    {
        if (edid is not { Length: >= 128 }) return null;
        ReadOnlySpan<byte> header = [0x00, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0x00];
        if (!edid.AsSpan(0, header.Length).SequenceEqual(header)) return null;
        for (int offset = 54; offset < 126; offset += 18)
        {
            if (edid[offset] != 0 || edid[offset + 1] != 0 || edid[offset + 2] != 0 || edid[offset + 3] != 0xfc) continue;
            string name = Encoding.ASCII.GetString(edid, offset + 5, 13).Split((char)10)[0].Trim(' ', '\0', '\r');
            if (name.Length > 0 && name.All(c => c is >= ' ' and <= '~')) return name;
        }
        return null;
    }

    internal static AppSettings ApplyNaming(AppSettings settings) =>
        settings.FileNamePattern == FileNamePattern.Default
            ? settings with { FileNamePattern = StandardFileNamePattern } : settings;
}

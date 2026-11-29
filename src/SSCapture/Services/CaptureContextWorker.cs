using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace SSCapture.Services;

// UIAプロバイダーは停止することがあるため、主プロセスのSTAやmutexより前の専用MTAでのみ呼ぶ。
internal static partial class CaptureContextWorker
{
    private static readonly JsonSerializerOptions JsonLineOptions = new(CaptureMetadata.JsonOptions) { WriteIndented = false };
    internal static CaptureContext Unavailable(string reason) => new(DateTimeOffset.Now,
        new("unavailable", reason), new("unavailable", reason), new("unavailable", reason), new("unavailable", reason));

    internal static int Run()
    {
        int result = 1;
        var thread = new Thread(() =>
        {
            try
            {
                Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
                object instance = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("e22ad333-b25f-460c-83d0-0581107395c9"), true)!)!;
                try
                {
                    var automation = (IAutomation)instance;
                    SetProviderTimeouts(instance);
                    Console.WriteLine("ready");
                    string? line;
                    while ((line = Console.ReadLine()) is not null && line.Length < 1024)
                    {
                        ContextRequest request = JsonSerializer.Deserialize<ContextRequest>(line)!;
                        if (request.ReadWebPasteFocus)
                        {
                            Console.WriteLine(JsonSerializer.Serialize(ReadWebPasteFocus(automation), JsonLineOptions));
                            continue;
                        }
                        if (request.Control is ControlLookup lookup)
                        {
                            string response = request.ReadControlLayout
                                ? JsonSerializer.Serialize(request.FrozenControlLayout ? ReadFrozenControlLayout(automation, lookup) : ReadControlLayout(automation, lookup), JsonLineOptions)
                                : JsonSerializer.Serialize(LookupControl(automation, lookup), JsonLineOptions);
                            Console.WriteLine(response);
                            continue;
                        }
                        PixelPoint point = request.Point ?? throw new InvalidDataException("画面部品の情報を取得する位置がありません。");
                        DateTimeOffset observed = DateTimeOffset.Now;
                        nint before = GetForegroundWindow(); GetWindowThreadProcessId(before, out uint beforePid);
                        ElementMetadata focused = ReadElement(() => automation.Focused());
                        if (focused.ProcessId == request.ParentProcessId || beforePid == request.ParentProcessId) focused = new("unavailable", "captureApplicationFocused", ObservedAt: observed);
                        ElementMetadata under = ReadElement(() => automation.FromPoint(new NativePoint(point.X, point.Y)));
                        nint after = GetForegroundWindow(); GetWindowThreadProcessId(after, out uint afterPid);
                        bool changed = before != after || beforePid != afterPid;
                        if (changed) focused = focused with { Status = "partial", Reason = "foregroundChangedDuringObservation" };
                        var foreground = ReadApplication(before);
                        if (changed) foreground = foreground with { Status = "partial", Reason = "foregroundChangedDuringObservation" };
                        var context = new CaptureContext(observed, focused with { ObservedAt = observed }, under with { ObservedAt = DateTimeOffset.Now }, foreground,
                            ReadApplication(GetAncestor(WindowFromPoint(new NativePoint(point.X, point.Y)), 2)), ForegroundChanged: changed, CompletedAt: DateTimeOffset.Now);
                        Console.WriteLine(JsonSerializer.Serialize(context, JsonLineOptions));
                    }
                    result = 0;
                }
                finally { Marshal.FinalReleaseComObject(instance); }
            }
            catch (Exception e) when (e is not OutOfMemoryException and not AccessViolationException) { Console.Error.WriteLine(e.GetType().Name); }
        });
        thread.SetApartmentState(ApartmentState.MTA); thread.Start(); thread.Join(); return result;
    }

    private static ElementMetadata ReadElement(Func<IElement> acquire)
    {
        IElement? element = null;
        try
        {
            element = acquire(); if (element is null) return new("unavailable", "elementNotAvailable");
            object? Value(int id) => element.Property(id);
            string? Text(int id) => Value(id) as string is { } text ? text[..Math.Min(text.Length, 2048)] : null;
            bool password = Value(30019) is not false; // 不明な場合もNameを読まない。
            if (password) return new("partial", "passwordOrUnknownNameExcluded", ControlType: Value(30003) as int?);
            PixelBounds? bounds = Value(30001) is double[] { Length: 4 } r && r.All(double.IsFinite)
                ? new((int)r[0], (int)r[1], (int)r[2], (int)r[3]) : null;
            return new("ok", AutomationId: Text(30011), ControlType: Value(30003) as int?, Name: password ? null : Text(30005),
                ClassName: Text(30012), FrameworkId: Text(30024), Bounds: bounds, ProcessId: Value(30002) as int?);
        }
        catch (COMException e) { return new(e.HResult == unchecked((int)0x80070005) ? "accessDenied" : "unavailable", $"HRESULT:0x{e.HResult:X8}"); }
        finally { if (element is not null) Marshal.FinalReleaseComObject(element); }
    }

    private static void SetProviderTimeouts(object instance)
    {
        nint unknown = Marshal.GetIUnknownForObject(instance), automation2 = 0;
        try
        {
            Guid id = new("34723aff-0c9d-49d0-9896-7ab52df8cd8a");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in id, out automation2));
            nint table = Marshal.ReadIntPtr(automation2);
            // SDK: IUIAutomationはIUnknown込み58スロット、IUIAutomation2のput_ConnectionTimeout=61/put_TransactionTimeout=63。
            foreach (int slot in new[] { 61, 63 })
                Marshal.ThrowExceptionForHR(Marshal.GetDelegateForFunctionPointer<PutTimeout>(Marshal.ReadIntPtr(table, slot * nint.Size))(automation2, 200));
        }
        finally { if (automation2 != 0) Marshal.Release(automation2); Marshal.Release(unknown); }
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PutTimeout(nint self, uint milliseconds);

    internal static ApplicationMetadata ReadApplication(nint window)
    {
        if (window == 0) return new("unavailable", "windowNotAvailable");
        GetWindowThreadProcessId(window, out uint pid);
        var title = new StringBuilder(2048); var cls = new StringBuilder(256);
        GetWindowText(window, title, title.Capacity); GetClassName(window, cls, cls.Capacity);
        PixelBounds? bounds = GetWindowRect(window, out NativeRect r) ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;
        string? path = null, reason = null;
        try { using var p = Process.GetProcessById((int)pid); path = p.MainModule?.FileName; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException) { reason = e is System.ComponentModel.Win32Exception ? "accessDenied" : "processExited"; }
        return new(reason is null ? "ok" : "partial", reason, (int)pid, path is null ? null : System.IO.Path.GetFileName(path), path, cls.ToString(), title.ToString(), bounds);
    }

    // Windows SDK 10.0.26100 UIAutomationClient.h の先頭vtable順。未使用メソッドもスロットを保持。
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomation
    {
        void CompareElements(nint a, nint b, out int same);
        void CompareRuntimeIds(nint a, nint b, out int same);
        IElement Root(); IElement FromHandle(nint handle); IElement FromPoint(NativePoint point); IElement Focused();
        nint RootWithCache(nint cache);
        IElement? FromHandleWithCache(nint handle, IAutomationCacheRequest cache);
        nint FromPointWithCache(NativePoint point, nint cache); nint FocusedWithCache(nint cache);
        nint CreateTreeWalker(nint condition);
        ITreeWalker ControlViewWalker();
        ITreeWalker ContentViewWalker();
        ITreeWalker RawViewWalker();
        nint RawViewCondition();
        nint ControlViewCondition();
        nint ContentViewCondition();
        IAutomationCacheRequest CreateCacheRequest();
    }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IElement
    {
        void SetFocus();
        [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_I4)] int[] RuntimeId();
        nint FindFirst(int scope, nint condition); nint FindAll(int scope, nint condition);
        nint FindFirstBuildCache(int scope, nint condition, nint cache); nint FindAllBuildCache(int scope, nint condition, nint cache);
        nint BuildUpdatedCache(nint cache);
        [return: MarshalAs(UnmanagedType.Struct)] object Property(int id);
        [return: MarshalAs(UnmanagedType.Struct)] object PropertyEx(int id, [MarshalAs(UnmanagedType.Bool)] bool ignoreDefault);
        [return: MarshalAs(UnmanagedType.Struct)] object CachedProperty(int id);
        [return: MarshalAs(UnmanagedType.Struct)] object CachedPropertyEx(int id, [MarshalAs(UnmanagedType.Bool)] bool ignoreDefault);
        nint CurrentPatternAs(int id, in Guid iid);
        nint CachedPatternAs(int id, in Guid iid);
        nint CurrentPattern(int id);
        nint CachedPattern(int id);
        nint CachedParent();
        IAutomationElementArray? CachedChildren();
    }
    [StructLayout(LayoutKind.Sequential)] private readonly record struct NativePoint(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(NativePoint p);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder text, int count);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(nint window, out NativeRect rect);
}

internal sealed record ContextRequest(PixelPoint? Point, int ParentProcessId, ControlLookup? Control = null,
    bool ReadControlLayout = false, bool FrozenControlLayout = false, bool ReadWebPasteFocus = false);

internal sealed class CaptureContextClient(Func<ProcessStartInfo>? startFactory = null, int? originatingProcessId = null) : IDisposable
{
    private Process? process;
    private readonly SemaphoreSlim gate = new(1);
    internal static CaptureContextClient Shared { get; } = new();
    internal bool IsStarted => process is not null;
    internal async Task<CaptureContext> ObserveAsync(Point point, bool enabled = true, int timeoutMilliseconds = 250)
    {
        if (!enabled) return CaptureContextWorker.Unavailable("disabled");
        var response = await RequestAsync<CaptureContext>(new(PixelPoint.From(point), originatingProcessId ?? Environment.ProcessId), timeoutMilliseconds);
        return response.Value ?? CaptureContextWorker.Unavailable(response.Error ?? "emptyResponse");
    }

    internal async Task<ControlHit?> FindControlAsync(ControlLookup lookup)
    {
        var response = await RequestAsync<ControlHit>(new(default, originatingProcessId ?? Environment.ProcessId, lookup), 250);
        return response.Value;
    }

    internal async Task<WebPasteFocus?> ObserveWebPasteFocusAsync()
    {
        var response = await RequestAsync<WebPasteFocus>(new(null, originatingProcessId ?? Environment.ProcessId, ReadWebPasteFocus: true), 650);
        return response.Value;
    }

    internal async Task<ControlLayout?> FindControlLayoutAsync(ControlLookup lookup)
    {
        var response = await RequestAsync<ControlLayout>(new(null, originatingProcessId ?? Environment.ProcessId, lookup, ReadControlLayout: true),
            1500, responseLimit: 2 * 1024 * 1024, waitForWorker: true);
        return response.Value;
    }

    internal async Task<ControlLayout?> FindFrozenControlLayoutAsync(ControlLookup lookup, int timeoutMilliseconds)
    {
        var response = await RequestAsync<ControlLayout>(new(null, originatingProcessId ?? Environment.ProcessId, lookup,
            ReadControlLayout: true, FrozenControlLayout: true), timeoutMilliseconds, responseLimit: 2 * 1024 * 1024);
        return response.Value;
    }

    private async Task<(T? Value, string? Error)> RequestAsync<T>(ContextRequest request, int timeoutMilliseconds, int responseLimit = 65536, bool waitForWorker = false) where T : class
    {
        if (!await gate.WaitAsync(waitForWorker ? timeoutMilliseconds : 0)) return (null, "workerBusy");
        try
        {
            // 初回はCLR/COM起動分を含む500ms、継続時は250ms。プロバイダー単体は200ms。
            using var timeout = new CancellationTokenSource(timeoutMilliseconds == 250 && (process is null || process.HasExited) ? 500 : timeoutMilliseconds);
            if (process is null || process.HasExited)
            {
                DisposeProcess();
                string? executable = Environment.ProcessPath;
                bool appHost = executable is not null && Path.GetFileName(executable).Equals("SSCapture.exe", StringComparison.OrdinalIgnoreCase);
                string dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
                var start = new ProcessStartInfo(appHost ? executable! : dotnet) { UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false) };
                if (!appHost) start.ArgumentList.Add(typeof(CaptureContextWorker).Assembly.Location);
                start.ArgumentList.Add("--capture-context-worker");
                process = Process.Start(startFactory?.Invoke() ?? start) ?? throw new IOException("画面部品の情報を取得する処理を開始できません。");
                _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                if (await ReadBoundedAsync(process.StandardOutput, 64, timeout.Token) != "ready") throw new IOException("画面部品の情報を取得する処理が応答しません。");
            }
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), timeout.Token);
            await process.StandardInput.FlushAsync(timeout.Token);
            string line = await ReadBoundedAsync(process.StandardOutput, responseLimit, timeout.Token);
            return (JsonSerializer.Deserialize<T>(line, CaptureMetadata.JsonOptions), null);
        }
        catch (OperationCanceledException) { DisposeProcess(); return (null, "timeout"); }
        catch (Exception e) when (e is IOException or InvalidOperationException or JsonException or System.ComponentModel.Win32Exception)
        { DisposeProcess(); return (null, e.GetType().Name); }
        finally { gate.Release(); }
    }
    private static async Task<string> ReadBoundedAsync(StreamReader reader, int limit, CancellationToken token)
    {
        var result = new StringBuilder(); var buffer = new char[1];
        while (result.Length <= limit)
        {
            if (await reader.ReadAsync(buffer.AsMemory(), token) == 0) throw new IOException("画面部品の情報を取得する処理が途中で終了しました。");
            if (buffer[0] == '\n') return result.ToString().TrimEnd('\r');
            result.Append(buffer[0]);
        }
        throw new IOException("画面部品の情報が大きすぎるため、取得を中止しました。");
    }
    private void DisposeProcess()
    {
        if (process is null) return;
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        process.Dispose(); process = null;
    }
    public void Dispose() => DisposeProcess();
}

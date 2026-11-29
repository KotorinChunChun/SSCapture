using KotorinToys;
using SSCapture.Maintenance;
using System.Xml.Linq;

internal static class StartupRegistrationTests
{
    internal static void Run(string output)
    {
        var store = new HostSettingsStore(Path.Combine(output, "startup-" + Guid.NewGuid().ToString("N")));
        var gateway = new Gateway();
        var tool = TargetValidator.Definition;
        bool installed = false;
        var service = new StandaloneStartup(store, gateway, tool, Path.Combine(output, "SSCapture.exe"), () => installed, externalReservations: () => []);
        static void Check(bool ok) { if (!ok) throw new Exception("自動起動の期待値不一致"); }
        Check(!service.State().Enabled && !service.SetEnabled(true).Success && gateway.Tasks.Count == 0);
        installed = true;
        Check(service.SetEnabled(true).Success && service.State().Enabled && gateway.Tasks.Count == 1);
        Check(store.Load().StartupModes[tool.Id] == "direct_task");
        Check(gateway.Tasks.Values.Single().Xml.Contains("--startup --launch-origin direct_task"));
        Check(service.SetEnabled(false).Success && !service.State().Enabled && gateway.Tasks.Count == 0);
        gateway.FailAfterCreate = true;
        Check(!service.SetEnabled(true).Success && gateway.Tasks.Count == 0 && store.Journal == null);
        Check(service.SetEnabled(true).Success);
        var own = store.Load().OwnedTasks[tool.Id];
        gateway.Tasks[own.Name] = new(own.Name, own.Xml.Replace("PT0S", "PT72H"));
        Check(!service.SetEnabled(false).Success && gateway.Tasks.Count == 1);
    }
    internal static void RunInstalled(Fixture fixture)
    {
        fixture.InstallPayload();
        fixture.Registration = fixture.Registration! with
        {
            Name = "SSCapture", Version = "0.1.3", Directory = fixture.Root + Path.DirectorySeparatorChar
        };
        fixture.Identity = new("SSCapture", "0.1.3", "0.1.3.0", "0.1.3.0");
        var store = new HostSettingsStore(Path.Combine(fixture.Base, "standalone-startup"));
        var gateway = new Gateway();
        var tool = TargetValidator.Definition;
        StandaloneStartup Open() => new(store, gateway, tool, Path.Combine(fixture.Root, "SSCapture.exe"),
            () => fixture.Validator.IsInstalledForStartup(fixture.Root), externalReservations: () => []);

        // 正式導入を照合し、説明書を開く他の処理があっても予約に必要な実行物を確認できる。
        using (var readme = new FileStream(Path.Combine(fixture.Root, "README.md"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try
            {
                fixture.Validator.Validate(fixture.Root, false, false);
                throw new Exception("更新・削除に使う説明書の照合が省略された");
            }
            catch (IOException) { }
            var initial = Open().State();
            if (initial is not { Enabled: false, CanChange: true })
                throw new Exception(initial.Detail);
            if (Directory.Exists(store.DirectoryPath) || gateway.Tasks.Count != 0)
                throw new Exception("状態取得で予約または共有設定が作成された");
            var enabled = Open().SetEnabled(true);
            if (!enabled.Success || Open().State() is not { Enabled: true, CanChange: true } || gateway.Tasks.Count != 1)
                throw new Exception(enabled.Detail);
            if (!Open().SetEnabled(false).Success || Open().State() is not { Enabled: false, CanChange: true } || gateway.Tasks.Count != 0)
                throw new Exception("単体予約の解除に失敗した");
        }
        if (!File.Exists(Path.Combine(store.DirectoryPath, "settings.json")))
            throw new Exception("共有設定が保存されていない");
        var registration = fixture.Registration;
        fixture.Registration = null;
        if (Open().State().CanChange || Open().SetEnabled(true).Success)
            throw new Exception("正式導入されていない配置から予約を変更できる");
        fixture.Registration = registration;

        var settings = store.Load();
        var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        string hostName = "KotorinToys." + sid + ".host";
        var host = gateway.Create(new(hostName, Path.Combine(fixture.Base, "KotorinToys.exe"), "--startup", fixture.Base,
            sid, "KotorinToys:" + settings.OwnerToken + ":host"));
        settings.StartupModes[tool.Id] = "via_kotorintoys";
        settings.OwnedTasks["host"] = new(host.Name, host.Fingerprint, host.Xml, host.SecurityDescriptor);
        store.Save(settings);
        if (Open().State() is not { Enabled: true, CanChange: false } ||
            Open().SetEnabled(true).Success || Open().SetEnabled(false).Success ||
            gateway.Tasks.Count != 1 || gateway.Read(hostName)?.Fingerprint != host.Fingerprint)
            throw new Exception("本体経由の予約を重複登録または変更した");

        settings.StartupModes.Remove(tool.Id);
        store.Save(settings);
        File.WriteAllText(Path.Combine(fixture.Root, "SSCapture.exe"), "tampered");
        if (Open().State().CanChange || Open().SetEnabled(true).Success ||
            gateway.Tasks.Count != 1 || gateway.Read(hostName)?.Fingerprint != host.Fingerprint)
            throw new Exception("配布物と異なる実行ファイルの予約が可能になった");
        fixture.CheckData();
    }

    sealed class Gateway : IStartupGateway
    {
        internal readonly Dictionary<string, ScheduledTaskState> Tasks = new();
        internal bool FailAfterCreate;
        public ScheduledTaskState? Read(string name) => Tasks.GetValueOrDefault(name);
        public ScheduledTaskState Create(TaskPlan plan)
        {
            if (Tasks.ContainsKey(plan.Name)) throw new IOException("同名予約");
            var state = Tasks[plan.Name] = new(plan.Name, Xml(plan));
            if (FailAfterCreate) { FailAfterCreate = false; throw new IOException("登録後に失敗"); }
            return state;
        }
        public ScheduledTaskState Restore(string name, string xml, string securityDescriptor = "") => Tasks[name] = new(name, xml, securityDescriptor);
        public void Delete(string name, string expectedFingerprint)
        {
            if (Read(name)?.Fingerprint != expectedFingerprint) throw new IOException("外部変更");
            Tasks.Remove(name);
        }
        static string Xml(TaskPlan plan)
        {
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            XElement E(string name, object? value) => new(ns + name, value);
            return new XDocument(new XElement(ns + "Task",
                E("RegistrationInfo", E("Description", plan.Marker)),
                E("Principals", E("Principal", new[] { E("UserId", plan.Sid), E("LogonType", "InteractiveToken"), E("RunLevel", "LeastPrivilege") })),
                E("Triggers", E("LogonTrigger", new[] { E("UserId", plan.Sid), E("Delay", "PT5S") })),
                E("Actions", E("Exec", new[] { E("Command", plan.Executable), E("Arguments", plan.Arguments), E("WorkingDirectory", plan.WorkingDirectory) })),
                E("Settings", new[] { E("ExecutionTimeLimit", "PT0S"), E("DisallowStartIfOnBatteries", "false"), E("StopIfGoingOnBatteries", "false"), E("MultipleInstancesPolicy", "IgnoreNew"), E("AllowHardTerminate", "false"), E("StartWhenAvailable", "true"), E("Enabled", "true") }))).ToString();
        }
    }
}

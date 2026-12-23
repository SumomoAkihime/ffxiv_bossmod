namespace BossMod;

sealed partial class IPCProvider
{
    private void RegisterConfiguration()
    {
        var config = Service.Config;
        Register("Config.Get", (string path) => config.TryFind(path, out var setting) ? ConfigValues.Format(setting.Field, config.GetValue(setting)) : null);
        Register("Config.Set", (string path, string value) => config.TryFind(path, out var setting) && ConfigValues.TryParse(setting.Field, value, out var parsed, out _) && config.Set(setting, parsed));
        Register("Config.SetTemporary", (string owner, string path, string value) => !string.IsNullOrEmpty(owner) && config.TryFind(path, out var setting)
            && ConfigValues.TryParse(setting.Field, value, out var parsed, out _) && config.SetTemporary(owner, setting, parsed));
        Register("Config.ClearTemporary", (string owner) => config.ClearTemporary(owner));
        Register("Config.Reset", (string path) =>
        {
            if (!config.TryFind(path, out var setting))
            {
                return false;
            }
            config.Reset(setting);
            return true;
        });

        var changed = Service.PluginInterface.GetIpcProvider<string, object>("BossMod.Config.Changed");
        var subscription = config.Changed.Subscribe(changed.SendMessage);
        _disposeActions += subscription.Dispose;

        var disabled = config.Get<BossModuleConfig>().DisabledByIPC;
        Register("Configuration.DisableModule", (string name, bool disable) => disable ? disabled.Add(name) : disabled.Remove(name));
        _disposeActions += disabled.Clear;
        Register("Configuration", (IReadOnlyList<string> args, bool save) => config.ConsoleCommand(args.ToArray(), save));
        Register("Configuration.SetTransient", (IReadOnlyList<string> args) =>
        {
            // Enumerating another plugin's list may block or re-enter IPC. Dispose must not wait for it.
            var values = args.ToArray();
            lock (_configurationGate)
                return _disposed ? new List<string> { "BossMod 配置接口已关闭" } : config.SetTransient(values);
        });
        Register("Configuration.ClearTransient", () =>
        {
            lock (_configurationGate)
                return _disposed ? 0 : config.ClearTransient();
        });

        var lastModified = DateTime.Now;
        var modified = config.Modified.Subscribe(() => lastModified = DateTime.Now);
        _disposeActions += modified.Dispose;
        Register("Configuration.LastModified", () => lastModified);
    }
}

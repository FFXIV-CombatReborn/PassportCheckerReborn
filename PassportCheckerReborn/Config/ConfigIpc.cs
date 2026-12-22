using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System;

namespace PassportCheckerReborn.Config;

public sealed class ConfigIpc : IDisposable
{
    private const string Prefix = "PassportCheckerReborn.Config.";

    private readonly ConfigStore store;
    private readonly ICallGateProvider<string, string?> get;
    private readonly ICallGateProvider<string, string, bool> set;
    private readonly ICallGateProvider<string, string, string, bool> setTemporary;
    private readonly ICallGateProvider<string, int> clearTemporary;
    private readonly ICallGateProvider<string, bool> reset;
    private readonly ICallGateProvider<string, object> changed;

    public ConfigIpc(IDalamudPluginInterface pluginInterface, ConfigStore store)
    {
        this.store = store;
        get = pluginInterface.GetIpcProvider<string, string?>($"{Prefix}Get");
        set = pluginInterface.GetIpcProvider<string, string, bool>($"{Prefix}Set");
        setTemporary = pluginInterface.GetIpcProvider<string, string, string, bool>($"{Prefix}SetTemporary");
        clearTemporary = pluginInterface.GetIpcProvider<string, int>($"{Prefix}ClearTemporary");
        reset = pluginInterface.GetIpcProvider<string, bool>($"{Prefix}Reset");
        changed = pluginInterface.GetIpcProvider<string, object>($"{Prefix}Changed");

        get.RegisterFunc(Get);
        set.RegisterFunc(Set);
        setTemporary.RegisterFunc(SetTemporary);
        clearTemporary.RegisterFunc(store.ClearTemporary);
        reset.RegisterFunc(Reset);
        store.Changed += OnChanged;
    }

    public void Dispose()
    {
        store.Changed -= OnChanged;
        get.UnregisterFunc();
        set.UnregisterFunc();
        setTemporary.UnregisterFunc();
        clearTemporary.UnregisterFunc();
        reset.UnregisterFunc();
    }

    private string? Get(string path)
    {
        return ConfigSchema.FindPath(path) is { IsSecret: false } setting ? ConfigJson.Format(setting.GetBoxed(store.Config)) : null;
    }

    private bool Set(string path, string value)
    {
        return ConfigSchema.FindPath(path) is { } setting && ConfigJson.TryParse(setting, value, out var parsed, out _) && store.Set(setting, parsed);
    }

    private bool SetTemporary(string owner, string path, string value)
    {
        return ConfigSchema.FindPath(path) is { } setting
            && ConfigJson.TryParse(setting, value, out var parsed, out _)
            && store.SetTemporary(owner, setting, parsed);
    }

    private bool Reset(string path)
    {
        if (ConfigSchema.FindPath(path) is not { } setting)
        {
            return false;
        }

        store.Reset(setting);
        return true;
    }

    private void OnChanged(ConfigSetting setting)
    {
        changed.SendMessage(setting.Path);
    }
}

using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PassportCheckerReborn.Config;
using System;
using System.Collections.Generic;

namespace PassportCheckerReborn;

public sealed partial class Plugin
{
    private static readonly ConfigSetting<bool> ShowPartyList = ConfigSchema.Get<bool>(PartyListConfig.Node, nameof(PartyListConfig.Show));

    private static readonly ConfigSetting<Dictionary<string, float>> OpacitiesSetting =
        ConfigSchema.Get<Dictionary<string, float>>(InterfaceConfig.Node, nameof(InterfaceConfig.WindowOpacities));
    private static readonly ConfigSetting<Dictionary<string, float>> BlursSetting =
        ConfigSchema.Get<Dictionary<string, float>>(InterfaceConfig.Node, nameof(InterfaceConfig.WindowBlurs));

    private readonly Dictionary<string, Action> settingReactions = new(StringComparer.Ordinal);
    private Dictionary<string, float> windowOpacities = [];
    private Dictionary<string, float> windowBlurs = [];
    private bool storingWindowAppearance;
    private ConfigIpc? configIpc;

    private void BuildSettingReactions()
    {
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.KeepOpenOnPartyChanges), KeepOpen.ApplySetting);
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.SortByTime), () =>
        {
            TimeSort.ApplySetting();
            PartyFinderManager.RefreshListings();
        });
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.NewestFirst), PartyFinderManager.RefreshListings);
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.ExpandPages), () =>
        {
            PageSize.ApplySetting();
            PartyFinderManager.RefreshListings();
        });
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.JobFilterButton), () =>
        {
            if (!Configuration.PartyFinder.JobFilterButton && JobFilter.Active)
            {
                JobFilter.Toggle();
            }
        });
        React(PartyFinderConfig.Node, nameof(PartyFinderConfig.ViewRecruitmentMenu), RecruitmentMenu.ApplySetting);
        React(InterfaceConfig.Node, nameof(InterfaceConfig.WindowOpacities), RestoreWindowAppearance);
        React(InterfaceConfig.Node, nameof(InterfaceConfig.WindowBlurs), RestoreWindowAppearance);
        React(FFLogsConfig.Node, nameof(FFLogsConfig.ClientId), SettingsWindow.SyncFFLogsClientId);
        React(FFLogsConfig.Node, nameof(FFLogsConfig.ClientSecret), SettingsWindow.SyncFFLogsClientSecret);
        React(TomestoneConfig.Node, nameof(TomestoneConfig.ApiKey), SettingsWindow.SyncTomestoneKey);
    }

    private void React(string node, string key, Action reaction)
    {
        var setting = ConfigSchema.FindNode(node)?.Find(key) ?? throw new ArgumentException($"{node}.{key} is not a setting.");
        settingReactions.Add(setting.Path, reaction);
    }

    private void OnSettingChanged(ConfigSetting setting)
    {
        if (settingReactions.TryGetValue(setting.Path, out var reaction))
        {
            reaction();
        }
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        var now = Environment.TickCount64;
        Settings.Update();
        CidCache.Update(now);
        BlacklistCache.Update(now);

        if (ConfigProblems.Take() is { } problems)
        {
            Notifications.AddNotification(new Notification
            {
                Title = "Passport Checker Reborn settings",
                Content = problems,
                MinimizedText = "Some settings need your attention.",
                Type = NotificationType.Warning,
                InitialDuration = TimeSpan.FromSeconds(30),
            });
        }
    }

    private static void OnActivePluginsChanged(IActivePluginsChangedEventArgs args)
    {
        if (args.Kind != PluginListInvalidationKind.Unloaded)
        {
            return;
        }

        foreach (var name in args.AffectedInternalNames)
        {
            _ = Framework.RunOnFrameworkThread(() => Settings.ClearTemporary(name));
        }
    }

    private void StoreWindowAppearance()
    {
        storingWindowAppearance = true;
        Store(OpacitiesSetting, windowOpacities);
        Store(BlursSetting, windowBlurs);
        storingWindowAppearance = false;

        static void Store(ConfigSetting<Dictionary<string, float>> setting, Dictionary<string, float> values)
        {
            if (HasSameValues(setting.Get(Configuration), values))
            {
                return;
            }

            if (values.Count == 0)
            {
                Settings.Reset(setting);
            }
            else
            {
                Settings.Set(setting, new Dictionary<string, float>(values));
            }
        }
    }

    private static bool HasSameValues(Dictionary<string, float> first, Dictionary<string, float> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }

        foreach (var (key, value) in first)
        {
            if (!second.TryGetValue(key, out var other) || other != value)
            {
                return false;
            }
        }

        return true;
    }

    private void RestoreWindowAppearance()
    {
        if (storingWindowAppearance)
        {
            return;
        }

        windowOpacities = new Dictionary<string, float>(Configuration.Interface.WindowOpacities);
        windowBlurs = new Dictionary<string, float>(Configuration.Interface.WindowBlurs);
        foreach (var window in WindowSystem.Windows)
        {
            if (window is Window known)
            {
                windowAppearance.Forget(known);
            }
        }
    }
}

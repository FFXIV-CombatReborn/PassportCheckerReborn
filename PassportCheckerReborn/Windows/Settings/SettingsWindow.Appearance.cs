using PassportCheckerReborn.Config;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private static readonly M3ColorChoice[] AccentPresets = M3Appearance.AccentPresets("Blue", InterfaceConfig.DefaultAccentColor);

    private static readonly ConfigSetting<float>[] SizeSettings =
    [
        Interface<float>(nameof(InterfaceConfig.UiTextScale)),
        Interface<float>(nameof(InterfaceConfig.UiElementScale)),
        Interface<float>(nameof(InterfaceConfig.UiPaddingScale)),
        Interface<float>(nameof(InterfaceConfig.UiMotionScale)),
    ];

    private static M3SettingsPage BuildAppearancePage()
    {
        var accent = Interface<Vector4>(nameof(InterfaceConfig.UiAccentColor));
        var motion = Interface<float>(nameof(InterfaceConfig.UiMotionScale));
        return new M3SettingsPage(M3Appearance.PageId, M3Appearance.PageLabel, M3Appearance.PageIcon, M3Appearance.PageDescription,
            new M3SettingsGroup("theme", "Theme", FontAwesomeIcon.Palette, "Applies to every Passport Checker Reborn window.",
                Entry(accent, () => SettingRows.ColorChoices(accent, AccentPresets)),
                Slider(nameof(InterfaceConfig.UiTextScale)),
                Slider(nameof(InterfaceConfig.UiTextContrast)),
                Slider(nameof(InterfaceConfig.UiElementScale)),
                Slider(nameof(InterfaceConfig.UiPaddingScale)),
                Entry(motion, () => DrawAnimationLength(motion)),
                Toggle(Interface<bool>(nameof(InterfaceConfig.UiCompactLayout))),
                Toggle(Interface<bool>(nameof(InterfaceConfig.UiInlineDescriptions))),
                Toggle(Interface<bool>(nameof(InterfaceConfig.UiIconSidebar))),
                new M3SettingsEntry("Reset sizes", DrawResetSizes)));
    }

    private static M3SettingsEntry Slider(string key)
    {
        var setting = Interface<float>(key);
        return Entry(setting, () => SettingRows.Slider(setting));
    }

    private void DrawAppearancePage()
    {
        appearancePage.Draw();
        _ = M3Appearance.WindowCard(this);
    }

    private static void DrawAnimationLength(ConfigSetting<float> motion)
    {
        var reduced = Plugin.PluginInterface.UiBuilder.ShouldUseReducedMotion;
        SettingRows.Slider(motion, !reduced, "Dalamud's Reduced Motion setting is active, so animations are currently off.");
    }

    private static void DrawResetSizes()
    {
        var isDefault = true;
        foreach (var setting in SizeSettings)
        {
            isDefault &= setting.Get(Configuration) == 1f;
        }

        if (M3Widgets.Button("##appearance_reset_sizes", "Reset sizes", M3ButtonStyle.Text, FontAwesomeIcon.Undo, enabled: !isDefault))
        {
            ResetSizes();
        }
    }

    private static void ResetSizes()
    {
        var store = Plugin.Settings;
        var previous = new float?[SizeSettings.Length];
        for (var i = 0; i < SizeSettings.Length; i++)
        {
            previous[i] = store.IsStored(SizeSettings[i]) ? SizeSettings[i].Get(store.Config) : null;
            store.Reset(SizeSettings[i]);
        }

        M3Snackbar.Show("Sizes reset to their defaults.", "Undo", () =>
        {
            for (var i = 0; i < SizeSettings.Length; i++)
            {
                if (previous[i] is { } value)
                {
                    store.Set(SizeSettings[i], value);
                }
            }
        });
    }
}

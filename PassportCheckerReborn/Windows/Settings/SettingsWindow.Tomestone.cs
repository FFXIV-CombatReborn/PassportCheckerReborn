using PassportCheckerReborn.Config;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private const string TomestoneAccountUrl = "https://tomestone.gg/profile/account";

    private string tomestoneApiKeyInput = Plugin.Configuration.Tomestone.ApiKey;
    private bool tomestoneGuideExpanded;

    private static readonly ConfigSetting<string> TomestoneKey = ConfigSchema.Get<string>(TomestoneConfig.Node, nameof(TomestoneConfig.ApiKey));

    private M3SettingsPage BuildTomestonePage()
    {
        return new M3SettingsPage("tomestone", "Tomestone", FontAwesomeIcon.Gem, "Prog points and clears from Tomestone.gg",
            new M3SettingsGroup("integration", "Integration", FontAwesomeIcon.Gem, null,
                Toggle(ConfigSchema.Get<bool>(TomestoneConfig.Node, nameof(TomestoneConfig.Enabled)))),
            new M3SettingsGroup("key", "API access", FontAwesomeIcon.Key, "Sent with each lookup.",
                Entry(TomestoneKey, () => SettingRows.Input(TomestoneKey, ref tomestoneApiKeyInput, "Paste your access token", 256, true)),
                new M3SettingsEntry("Save API key", DrawTomestoneSave)));
    }

    internal void SyncTomestoneKey()
    {
        tomestoneApiKeyInput = Configuration.Tomestone.ApiKey;
    }

    private void DrawTomestoneSave()
    {
        var s = M3.Scheme;
        BeginActionRow();
        if (M3Widgets.Button("##tomestone_save", "Save", M3ButtonStyle.Filled, FontAwesomeIcon.Save))
        {
            tomestoneApiKeyInput = tomestoneApiKeyInput.Trim();
            SettingRows.StoreInput(TomestoneKey, tomestoneApiKeyInput);
        }

        if (tomestoneApiKeyInput != Configuration.Tomestone.ApiKey)
        {
            StatusLine(FontAwesomeIcon.PencilAlt, "Unsaved changes.", s.Warning);
        }
        else if (Configuration.Tomestone.HasKey)
        {
            StatusLine(FontAwesomeIcon.CheckCircle, "API key saved.", s.Success);
        }
    }

    private void DrawTomestonePage()
    {
        var s = M3.Scheme;
        if (Configuration.Tomestone is { Enabled: true, HasKey: false })
        {
            M3Widgets.Banner("##tomestone_missing", "Tomestone is turned on, but no API key is saved yet. Add one below.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        tomestonePage.Draw();

        using var guide = M3ExpandableCard.Begin("tomestone_guide", "How to get an API key", ref tomestoneGuideExpanded,
                   FontAwesomeIcon.QuestionCircle);
        if (guide.Expanded)
        {
            if (StepRow(1, "Open your Tomestone account settings.", "tomestone_step_open", "Open", FontAwesomeIcon.ExternalLinkAlt))
            {
                OpenUrl(TomestoneAccountUrl);
            }

            StepRow(2, "Scroll down to the \"API access token\" section.");
            StepRow(3, "Click \"Generate access token\".");
            StepRow(4, "Paste the token into the field above.");
            StepRow(5, "Click Save.");
            StatusLine(FontAwesomeIcon.ShieldAlt, "Keep your token private. It grants access to your Tomestone account data.", s.Warning);
        }
    }
}

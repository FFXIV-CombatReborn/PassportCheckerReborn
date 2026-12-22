using PassportCheckerReborn.Config;
using System;
using System.Numerics;
using System.Threading.Tasks;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private const string FFLogsClientsUrl = "https://www.fflogs.com/api/clients/";
    private const string FFLogsExampleClientName = "PassportCheckerReborn";
    private const string FFLogsExampleRedirectUrl = "https://example.com/";

    private string fflogsClientIdInput = Plugin.Configuration.FFLogs.ClientId;
    private string fflogsClientSecretInput = Plugin.Configuration.FFLogs.ClientSecret;
    private string fflogsTestMessage = string.Empty;
    private bool fflogsTestSucceeded;
    private bool fflogsTestInProgress;
    private bool fflogsGuideExpanded;

    private static readonly ConfigSetting<string> FFLogsClientId = ConfigSchema.Get<string>(FFLogsConfig.Node, nameof(FFLogsConfig.ClientId));
    private static readonly ConfigSetting<string> FFLogsClientSecret = ConfigSchema.Get<string>(FFLogsConfig.Node, nameof(FFLogsConfig.ClientSecret));

    private M3SettingsPage BuildFFLogsPage()
    {
        return new M3SettingsPage("fflogs", "FFLogs", FontAwesomeIcon.ChartBar, "Clears and parses from FFLogs",
            new M3SettingsGroup("integration", "Integration", FontAwesomeIcon.ChartBar, null,
                Toggle(ConfigSchema.Get<bool>(FFLogsConfig.Node, nameof(FFLogsConfig.Enabled)))),
            new M3SettingsGroup("client", "API client", FontAwesomeIcon.Key, "Create a client on FFLogs, then paste its ID and secret here.",
                Entry(FFLogsClientId, () => SettingRows.Input(FFLogsClientId, ref fflogsClientIdInput, "Paste your client ID", 128)),
                Entry(FFLogsClientSecret, () => SettingRows.Input(FFLogsClientSecret, ref fflogsClientSecretInput, "Paste your client secret", 128, true)),
                new M3SettingsEntry("Save & test credentials", DrawFFLogsSave)));
    }

    internal void SyncFFLogsClientId()
    {
        fflogsClientIdInput = Configuration.FFLogs.ClientId;
        fflogsTestMessage = string.Empty;
    }

    internal void SyncFFLogsClientSecret()
    {
        fflogsClientSecretInput = Configuration.FFLogs.ClientSecret;
        fflogsTestMessage = string.Empty;
    }

    private void DrawFFLogsSave()
    {
        var cfg = Configuration.FFLogs;
        var s = M3.Scheme;
        var testing = fflogsTestInProgress;
        BeginActionRow();
        if (M3Widgets.Button("##fflogs_save", testing ? "Testing…" : "Save & test", M3ButtonStyle.Filled,
                testing ? FontAwesomeIcon.HourglassHalf : FontAwesomeIcon.Plug, enabled: !testing))
        {
            SaveAndTestFFLogsCredentials();
        }

        if (testing)
        {
            StatusLine(FontAwesomeIcon.HourglassHalf, "Checking your credentials with FFLogs…", s.OnSurfaceVariant);
        }
        else if (fflogsClientIdInput != cfg.ClientId || fflogsClientSecretInput != cfg.ClientSecret)
        {
            StatusLine(FontAwesomeIcon.PencilAlt, "Unsaved changes.", s.Warning);
        }
        else if (!string.IsNullOrEmpty(fflogsTestMessage))
        {
            StatusLine(fflogsTestSucceeded ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.TimesCircle,
                fflogsTestMessage, fflogsTestSucceeded ? s.Success : s.Error);
        }
    }

    private void DrawFFLogsPage()
    {
        var s = M3.Scheme;
        if (Configuration.FFLogs is { Enabled: true, HasCredentials: false })
        {
            M3Widgets.Banner("##fflogs_missing", "FFLogs is turned on, but no API client is saved yet. Add one below.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        fflogsPage.Draw();

        using (var guide = M3ExpandableCard.Begin("fflogs_guide", "How to get API credentials", ref fflogsGuideExpanded,
                   FontAwesomeIcon.QuestionCircle))
        {
            if (guide.Expanded)
            {
                if (StepRow(1, "Open the FFLogs API clients page.", "fflogs_step_open", "Open", FontAwesomeIcon.ExternalLinkAlt))
                {
                    OpenUrl(FFLogsClientsUrl);
                }

                StepRow(2, "Click \"Create Client\" in the top-right corner.");
                CopyStepRow(3, $"Enter a client name, such as {FFLogsExampleClientName}.", "fflogs_step_name", FFLogsExampleClientName);
                CopyStepRow(4, $"Enter any redirect URL, such as {FFLogsExampleRedirectUrl}", "fflogs_step_redirect", FFLogsExampleRedirectUrl);
                StepRow(5, "Leave \"Public Client\" unchecked.");
                StepRow(6, "Copy the generated client ID and secret into the fields above.");
                StepRow(7, "Click Save & test to check them.");
                StatusLine(FontAwesomeIcon.ShieldAlt, "The client secret is only shown once. Keep it private.", s.Warning);
            }
        }
    }

    private void SaveAndTestFFLogsCredentials()
    {
        var clientId = fflogsClientIdInput.Trim();
        var clientSecret = fflogsClientSecretInput.Trim();
        SettingRows.StoreInput(FFLogsClientId, clientId);
        SettingRows.StoreInput(FFLogsClientSecret, clientSecret);
        fflogsClientIdInput = clientId;
        fflogsClientSecretInput = clientSecret;
        fflogsTestMessage = string.Empty;
        fflogsTestInProgress = true;

        _ = TestFFLogsCredentialsAsync();
    }

    private async Task TestFFLogsCredentialsAsync()
    {
        try
        {
            var accepted = await plugin.FFLogsService.TestCredentialsAsync(
                Configuration.FFLogs.ClientId,
                Configuration.FFLogs.ClientSecret);

            fflogsTestSucceeded = accepted;
            fflogsTestMessage = accepted ? "FFLogs accepted these credentials." : "FFLogs rejected these credentials.";
        }
        catch (Exception ex)
        {
            fflogsTestSucceeded = false;
            fflogsTestMessage = $"The test failed: {ex.Message}";
            Plugin.Log.Warning(ex, "[SettingsWindow] FFLogs credential test failed.");
        }
        finally
        {
            fflogsTestInProgress = false;
        }
    }
}

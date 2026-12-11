namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private static readonly M3ColorChoice[] AccentPresets = M3Appearance.AccentPresets("Blue", Configuration.DefaultAccentColor);

    private void DrawAppearancePage()
    {
        if (M3Appearance.ThemeCard("Passport Checker Reborn", AccentPresets))
        {
            savePending = true;
        }

        _ = M3Appearance.WindowCard(this);
    }
}

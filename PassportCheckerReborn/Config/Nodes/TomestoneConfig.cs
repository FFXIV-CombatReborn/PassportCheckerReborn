namespace PassportCheckerReborn.Config;

[ConfigNode(Node)]
public sealed class TomestoneConfig
{
    public const string Node = "tomestone";

    [LegacyKey("EnableTomestoneIntegration")]
    [Setting("Show Tomestone data in overlays", "Adds a Tomestone column with prog points and clears. In the member info overlay, click Tomestone to look up the listing's duty.")]
    public bool Enabled { get; set; } = true;

    [LegacyKey("TomestoneApiKey")]
    [Setting("API key", "Your Tomestone.gg access token.", Secret = true)]
    public string ApiKey { get; set; } = string.Empty;

    public bool HasKey => !string.IsNullOrEmpty(ApiKey);
}

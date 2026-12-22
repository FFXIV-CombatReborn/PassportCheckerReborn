namespace PassportCheckerReborn.Config;

[ConfigNode(Node)]
public sealed class FFLogsConfig
{
    public const string Node = "fflogs";

    [LegacyKey("EnableFFLogsIntegrationOverlay")]
    [Setting("Show FFLogs data in overlays", "Adds an FFLogs column with clears and parses to the member info and party list overlays.")]
    public bool Enabled { get; set; }

    [LegacyKey("FFLogsClientId")]
    [Setting("Client ID", "The ID of the API client you created on FFLogs.", Secret = true)]
    public string ClientId { get; set; } = string.Empty;

    [LegacyKey("FFLogsClientSecret")]
    [Setting("Client secret", "The secret FFLogs showed you when you created the client.", Secret = true)]
    public string ClientSecret { get; set; } = string.Empty;

    public bool HasCredentials => !string.IsNullOrEmpty(ClientId) && !string.IsNullOrEmpty(ClientSecret);
}

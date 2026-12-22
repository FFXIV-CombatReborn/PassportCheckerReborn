using PassportCheckerReborn.Config;

namespace PassportCheckerReborn;

public sealed class Configuration
{
    public FFLogsConfig FFLogs { get; } = new();
    public InterfaceConfig Interface { get; } = new();
    public OverlayConfig Overlays { get; } = new();
    public PartyFinderConfig PartyFinder { get; } = new();
    public PartyListConfig PartyList { get; } = new();
    public TomestoneConfig Tomestone { get; } = new();
}

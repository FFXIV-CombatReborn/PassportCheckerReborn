namespace PassportCheckerReborn.Config;

[ConfigNode(Node)]
public sealed class PartyListConfig
{
    public const string Node = "partylist";

    [LegacyKey("ShowPartyListOverlay")]
    [Setting("Show party list overlay", "Shows lookups for your current party. You can also toggle it with /pcrparty.")]
    public bool Show { get; set; }

    [LegacyKey("PartyListOverlayPosition")]
    [DependsOn(nameof(Show))]
    [Setting("Position", "Where the overlay sits relative to the party list. Unbound lets you drag it anywhere.")]
    public PartyListOverlayPosition Position { get; set; } = PartyListOverlayPosition.Left;

    [LegacyKey("HidePartyListInDuty")]
    [DependsOn(nameof(Show))]
    [Setting("Hide in duties", "Hides the party list overlay while you're in a duty.")]
    public bool HideInDuty { get; set; } = true;

    [LegacyKey("HidePartyListInCombat")]
    [DependsOn(nameof(Show))]
    [Setting("Hide in combat", "Hides the party list overlay while you're in combat.")]
    public bool HideInCombat { get; set; } = true;
}

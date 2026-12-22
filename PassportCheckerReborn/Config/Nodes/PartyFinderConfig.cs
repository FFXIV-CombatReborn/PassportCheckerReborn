namespace PassportCheckerReborn.Config;

[ConfigNode(Node)]
public sealed class PartyFinderConfig
{
    public const string Node = "partyfinder";

    [LegacyKey("PreventAutoClosingOnPartyChanges2")]
    [Setting("Keep the listing open when your party changes", "Stops the Party Finder closing itself when your party changes, and reloads the listing you were viewing.")]
    public bool KeepOpenOnPartyChanges { get; set; }

    [LegacyKey("EnableTrueTimeBasedSorting")]
    [Setting("True time-based sorting", "Orders each page by the time listings have left, instead of grouping them by duty.")]
    public bool SortByTime { get; set; }

    [LegacyKey("TimeSortNewestFirst")]
    [DependsOn(nameof(SortByTime))]
    [Setting("Order", "The Party Finder's own sort button flips it.", Keywords = "newest oldest first")]
    public bool NewestFirst { get; set; } = true;

    [LegacyKey("ExpandListingsTo100PerPage")]
    [Setting("Show 100 listings per page", "Asks the server for 100 listings at a time instead of 50.")]
    public bool ExpandPages { get; set; }

    [LegacyKey("EnableAutomaticRefresh")]
    [Setting("Refresh listings automatically", "Reloads the Party Finder list on a timer while you're browsing it.")]
    public bool AutoRefresh { get; set; }

    [LegacyKey("AutoRefreshIntervalSeconds")]
    [DependsOn(nameof(AutoRefresh))]
    [SettingRange(10, 120, 1, Format = "%.0f s")]
    [Setting("Refresh interval", "How many seconds to wait between refreshes.")]
    public int AutoRefreshSeconds { get; set; } = 30;

    [LegacyKey("EnableOneClickJobFilter")]
    [Setting("One-click job filter button", "Adds a button above the Party Finder that hides high-end duty listings with no open slot for your current job.")]
    public bool JobFilterButton { get; set; }

    [LegacyKey("RightClickPlayerNameForRecruitment3")]
    [Setting("Right-click a name to view their recruitment", "Adds View Recruitment to a player's context menu, which opens their Party Finder listing.")]
    public bool ViewRecruitmentMenu { get; set; }
}

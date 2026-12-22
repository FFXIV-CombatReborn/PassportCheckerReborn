using PassportCheckerReborn.Config;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private static readonly M3Segment[] TimeSortSegments =
    [
        new("Newest first", FontAwesomeIcon.SortAmountDown),
        new("Oldest first", FontAwesomeIcon.SortAmountUp),
    ];

    private M3SettingsPage BuildGeneralPage()
    {
        var keepOpen = PartyFinder<bool>(nameof(PartyFinderConfig.KeepOpenOnPartyChanges));
        var sortByTime = PartyFinder<bool>(nameof(PartyFinderConfig.SortByTime));
        var newestFirst = PartyFinder<bool>(nameof(PartyFinderConfig.NewestFirst));
        var expandPages = PartyFinder<bool>(nameof(PartyFinderConfig.ExpandPages));
        var refreshSeconds = PartyFinder<int>(nameof(PartyFinderConfig.AutoRefreshSeconds));
        var highlightColor = Overlay<System.Numerics.Vector4>(nameof(OverlayConfig.KnownPlayerColor));

        return new M3SettingsPage("general", "General", FontAwesomeIcon.SlidersH, "Party Finder quality-of-life options",
            new M3SettingsGroup("details", "Listing details", FontAwesomeIcon.AddressCard, null,
                Nested(Toggle(Overlay<bool>(nameof(OverlayConfig.HighlightKnownPlayers))),
                    Entry(highlightColor, () => SettingRows.Color(highlightColor))),
                Toggle(Overlay<bool>(nameof(OverlayConfig.ShowJobIcons))),
                Entry(keepOpen, () => SettingRows.Switch(keepOpen, !plugin.KeepOpen.Unavailable))),
            new M3SettingsGroup("listings", "Listings", FontAwesomeIcon.ListUl, null,
                Nested(Entry(sortByTime, () => SettingRows.Switch(sortByTime, !plugin.TimeSort.Unavailable)),
                    Entry(newestFirst, () => SettingRows.Segmented(newestFirst, TimeSortSegments, !plugin.TimeSort.Unavailable))),
                Entry(expandPages, () => SettingRows.Switch(expandPages, !plugin.PageSize.Unavailable)),
                Nested(Toggle(PartyFinder<bool>(nameof(PartyFinderConfig.AutoRefresh))),
                    Entry(refreshSeconds, () => SettingRows.Slider(refreshSeconds))),
                Toggle(PartyFinder<bool>(nameof(PartyFinderConfig.JobFilterButton))),
                Toggle(PartyFinder<bool>(nameof(PartyFinderConfig.ViewRecruitmentMenu)))),
            new M3SettingsGroup("blacklist", "Blacklist", FontAwesomeIcon.UserSlash, null,
                Toggle(Overlay<bool>(nameof(OverlayConfig.FlagBlacklisted))),
                new M3SettingsEntry("Refresh blacklist", DrawBlacklistRefresh)));
    }

    private void DrawBlacklistRefresh()
    {
        if (M3Widgets.RowButton("Refresh blacklist###blacklist_refresh", "Refresh",
                "Re-reads your blacklist from the game and saves it.", icon: FontAwesomeIcon.Sync))
        {
            plugin.BlacklistMonitor.Refresh();
        }
    }
}

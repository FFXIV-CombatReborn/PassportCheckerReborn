using Dalamud.Interface.Utility.Raii;
using PassportCheckerReborn.Config;
using PassportCheckerReborn.Integrations.FFLogs;
using PassportCheckerReborn.Integrations.Tomestone;
using PassportCheckerReborn.Players;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private static readonly M3Segment[] OverlaySideSegments =
    [
        new("Left", FontAwesomeIcon.ArrowLeft),
        new("Right", FontAwesomeIcon.ArrowRight),
    ];

    private const string PreviewDuty = "One Winged Angel (Ultimate)";
    private static readonly string[] PreviewDuties = [PreviewDuty];
    private static readonly (PartyMemberInfo Member, TomestoneCharacterInfo Tomestone, EncounterParseResult FFLogs)[] PreviewMembers =
    [
        (new("Example Tia", "Faerie", "PLD"), new() { TotalClears = 6, CompletionWeek = "Week 4" },
            new(true, true, 6, 91, null, null) { CurrentJobBestParse = 91 }),
        (new("This'is Thancred", "Siren", "WHM"), new() { ProgPoint = "Phase 2", DisplayPercent = "35%" },
            new(true, true, 0, null, 35, null)),
    ];

    private bool previewMemberInfo;
    private bool previewPartyList;
    private Vector2 memberPreviewSize = new(300f, 160f);
    private Vector2 partyPreviewSize = new(350f, 160f);

    private M3SettingsPage BuildOverlaysPage()
    {
        var side = Overlay<bool>(nameof(OverlayConfig.OnLeftSide));
        var position = PartyList<PartyListOverlayPosition>(nameof(PartyListConfig.Position));
        return new M3SettingsPage("overlays", "Overlays", FontAwesomeIcon.LayerGroup, "What the member info and party list overlays show",
            new M3SettingsGroup("member_info", "Member info overlay", FontAwesomeIcon.Users, "Appears beside a Party Finder listing's details.",
                Nested(Toggle(Overlay<bool>(nameof(OverlayConfig.ShowMemberInfo))),
                    Toggle(Overlay<bool>(nameof(OverlayConfig.HighEndOnly))),
                    Entry(side, () => SettingRows.Segmented(side, OverlaySideSegments)),
                    Toggle(Overlay<bool>(nameof(OverlayConfig.ShowResolvedNames))))),
            new M3SettingsGroup("party_list", "Party list overlay", FontAwesomeIcon.UserFriends,
                "FFLogs and Tomestone data for your current party, next to the party list. Includes a duty picker for encounter-specific lookups.",
                Nested(Toggle(PartyList<bool>(nameof(PartyListConfig.Show))),
                    Entry(position, () => SettingRows.Combo(position)),
                    Toggle(PartyList<bool>(nameof(PartyListConfig.HideInDuty))),
                    Toggle(PartyList<bool>(nameof(PartyListConfig.HideInCombat))))),
            new M3SettingsGroup("preview", "Preview", FontAwesomeIcon.Eye, "Sample players and lookup results.",
                new M3SettingsEntry("Preview member info party list overlay", DrawPreviewToggles)));
    }

    private void DrawOverlaysPage()
    {
        var cfg = Configuration;
        if (cfg.PartyList.Show && !cfg.FFLogs.Enabled && !cfg.Tomestone.Enabled)
        {
            M3Widgets.Banner("##party_list_needs_source",
                "The party list overlay stays hidden until FFLogs or Tomestone is turned on.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        overlaysPage.Draw();
    }

    private void DrawPreviewToggles()
    {
        var cfg = Configuration;
        var canPreviewPartyList = CanPreviewPartyList(cfg);
        previewMemberInfo &= cfg.Overlays.ShowMemberInfo;
        previewPartyList &= canPreviewPartyList;
        M3Widgets.RowSwitch("Preview member info overlay", ref previewMemberInfo,
            cfg.Overlays.ShowMemberInfo ? null : "Turn on the member info overlay to preview it.", enabled: cfg.Overlays.ShowMemberInfo);
        M3Widgets.RowSwitch("Preview party list overlay", ref previewPartyList,
            canPreviewPartyList ? null : "Turn on the party list overlay and at least one integration to preview it.", enabled: canPreviewPartyList);
    }

    private static bool CanPreviewPartyList(Configuration cfg) => cfg.PartyList.Show
        && (cfg.Tomestone.Enabled || cfg.FFLogs.Enabled);

    private void DrawOverlayPreviews()
    {
        if (IsMinimized || !IsOpen)
        {
            return;
        }

        var cfg = Configuration;
        var showMember = previewMemberInfo && cfg.Overlays.ShowMemberInfo;
        var showParty = previewPartyList && CanPreviewPartyList(cfg);
        if (!showMember && !showParty)
        {
            return;
        }

        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var viewport = ImGui.GetWindowViewport();
        var gap = M3.Space2;
        var memberSide = cfg.Overlays.OnLeftSide ? PartyListOverlayPosition.Left : PartyListOverlayPosition.Right;
        var partySide = cfg.PartyList.Position;

        Vector2 BesideSettings(PartyListOverlayPosition side, Vector2 size) => side switch
        {
            PartyListOverlayPosition.Left => new(min.X - size.X - gap, min.Y),
            PartyListOverlayPosition.Above => new(min.X, min.Y - size.Y - gap),
            PartyListOverlayPosition.Below => new(min.X, max.Y + gap),
            _ => new(max.X + gap, min.Y),
        };

        Vector2 ClampToViewport(Vector2 position, Vector2 size) => Vector2.Clamp(position, viewport.WorkPos,
            Vector2.Max(viewport.WorkPos, viewport.WorkPos + viewport.WorkSize - size));

        Vector2 PositionPreview(PartyListOverlayPosition side, Vector2 size)
        {
            var preferred = BesideSettings(side, size);
            var opposite = side switch
            {
                PartyListOverlayPosition.Left => PartyListOverlayPosition.Right,
                PartyListOverlayPosition.Above => PartyListOverlayPosition.Below,
                PartyListOverlayPosition.Below => PartyListOverlayPosition.Above,
                _ => PartyListOverlayPosition.Left,
            };
            var alternate = BesideSettings(opposite, size);
            var clamped = ClampToViewport(preferred, size);
            return clamped != preferred && ClampToViewport(alternate, size) == alternate ? alternate : clamped;
        }

        var memberPosition = PositionPreview(memberSide, memberPreviewSize);
        if (showMember)
        {
            memberPreviewSize = DrawOverlayPreviewWindow("##PCRMemberInfoPreview", memberPosition, cfg, memberInfo: true);
        }

        if (showParty)
        {
            var partyPosition = PositionPreview(partySide, partyPreviewSize);
            if (showMember && partyPosition.X < memberPosition.X + memberPreviewSize.X && partyPosition.X + partyPreviewSize.X > memberPosition.X
                && partyPosition.Y < memberPosition.Y + memberPreviewSize.Y && partyPosition.Y + partyPreviewSize.Y > memberPosition.Y)
            {
                var belowMember = memberPosition.Y + memberPreviewSize.Y + gap;
                partyPosition.Y = belowMember + partyPreviewSize.Y <= viewport.WorkPos.Y + viewport.WorkSize.Y
                    ? belowMember : memberPosition.Y - partyPreviewSize.Y - gap;
                partyPosition = ClampToViewport(partyPosition, partyPreviewSize);
            }

            partyPreviewSize = DrawOverlayPreviewWindow("##PCRPartyListPreview", partyPosition, cfg, memberInfo: false);
        }
    }

    private static Vector2 DrawOverlayPreviewWindow(string id, Vector2 position, Configuration cfg, bool memberInfo)
    {
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoFocusOnAppearing
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize;
        ImGui.SetNextWindowPos(position, ImGuiCond.Always);
        var visible = ImGui.Begin(id, flags);
        try
        {
            if (visible)
            {
                DrawOverlayPreviewContents(cfg, memberInfo);
            }

            return ImGui.GetWindowSize();
        }
        finally
        {
            ImGui.End();
        }
    }

    private static void DrawOverlayPreviewContents(Configuration cfg, bool memberInfo)
    {
        var showTomestone = cfg.Tomestone.Enabled;
        var showFFLogs = cfg.FFLogs.Enabled;
        var hasTomestone = showTomestone && cfg.Tomestone.HasKey;
        var hasFFLogs = showFFLogs && cfg.FFLogs.HasCredentials;
        if (memberInfo)
        {
            OverlayWidgets.Header("Member Info", PreviewDuty);
        }
        else
        {
            using var disabledAlpha = ImRaii.PushStyle(ImGuiStyleVar.DisabledAlpha, 1f);
            using var disabled = ImRaii.Disabled(true);
            OverlayWidgets.PartyHeader(PreviewDuty);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        if (OverlayWidgets.BeginMemberTable("##preview_members", hasTomestone, hasFFLogs))
        {
            for (var i = 0; i < PreviewMembers.Length; i++)
            {
                var (member, tomestone, fflogs) = PreviewMembers[i];
                ImGui.TableNextRow();
                if (memberInfo && i == 0 && cfg.Overlays.HighlightKnownPlayers)
                {
                    var color = cfg.Overlays.KnownPlayerColor with { W = 0.18f };
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.ColorConvertFloat4ToU32(color));
                }

                ImGui.TableNextColumn();
                if (cfg.Overlays.ShowJobIcons)
                {
                    OverlayWidgets.JobIcon(member.JobAbbreviation);
                    ImGui.SameLine();
                }

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(memberInfo && !cfg.Overlays.ShowResolvedNames ? $"Player {i + 1}" : $"{member.Name}@{member.World}");
                if (hasTomestone)
                {
                    ImGui.TableNextColumn();
                    OverlayWidgets.TomestoneCell(tomestone);
                }

                if (hasFFLogs)
                {
                    ImGui.TableNextColumn();
                    OverlayWidgets.FFLogsCell(fflogs, member);
                }
            }

            ImGui.EndTable();
        }

        using var footerAlpha = ImRaii.PushStyle(ImGuiStyleVar.DisabledAlpha, 1f);
        using var footer = ImRaii.Disabled(true);
        if (!memberInfo)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            var dutyIndex = 0;
            OverlayWidgets.DutySelector("##preview_duty", ref dutyIndex, PreviewDuties);
        }

        if (showTomestone || showFFLogs)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            OverlayWidgets.LookupButtons(cfg);
        }
    }
}

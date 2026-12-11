using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Component.GUI;
using PassportCheckerReborn.Integrations.FFLogs;
using PassportCheckerReborn.Integrations.Tomestone;
using PassportCheckerReborn.Players;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class MemberInfoWindow(Plugin plugin) : M3Window("PF Member Info##PFCheckerOverlay",
           ImGuiWindowFlags.NoTitleBar |
               ImGuiWindowFlags.NoResize |
               ImGuiWindowFlags.NoMove |
               ImGuiWindowFlags.NoScrollbar |
               ImGuiWindowFlags.AlwaysAutoResize)
{
    private const float AddonGap = 10f;
    private const double LookupRevealDuration = 0.22;

    private readonly Plugin plugin = plugin;

    private ConcurrentDictionary<ulong, EncounterParseResult?>? fflogsResults;
    private ConcurrentDictionary<ulong, TomestoneCharacterInfo?>? tomestoneResults;
    private bool fflogsLoading;
    private bool tomestoneLoading;

    private int lastListingGeneration = -1;

    private Vector2 lastWindowSize = new(300f, 200f);
    private bool drewResolvingButton;
    private double? lookupRevealStart;
    private float lookupReveal = 1f;

    protected override unsafe void PreDrawThemed()
    {
        AllowPinning = false;
        AllowClickthrough = false;
        IsPinned = false;
        IsClickthrough = false;

        var addonPtr = Plugin.GameGui.GetAddonByName("LookingForGroupDetail", 1);
        if (addonPtr.IsNull)
        {
            return;
        }

        var addon = (AtkUnitBase*)addonPtr.Address;
        if (!addon->IsVisible)
        {
            return;
        }

        UpdateLookupReveal();

        var viewport = ImGui.GetMainViewport();
        var screenLeft = viewport.Pos.X;
        var screenRight = viewport.Pos.X + viewport.Size.X;
        var top = viewport.Pos.Y + addon->Y;

        if (Plugin.Configuration.ShowOverlayOnLeftSide)
        {
            var right = MathF.Min(MathF.Max(screenLeft + addon->X - AddonGap, screenLeft + lastWindowSize.X), screenRight);
            ImGui.SetNextWindowPos(new Vector2(right, top), ImGuiCond.Always, new Vector2(1f, 0f));
            Position = null;
        }
        else
        {
            var left = screenLeft + addon->X + addon->GetScaledWidth(true) + AddonGap;
            Position = new Vector2(MathF.Max(MathF.Min(left, screenRight - lastWindowSize.X), screenLeft), top);
        }
    }

    public override void Draw()
    {
        drewResolvingButton = false;
        var cfg = Plugin.Configuration;
        var partyFinder = plugin.PartyFinderManager;

        if (partyFinder.ListingGeneration != lastListingGeneration)
        {
            lastListingGeneration = partyFinder.ListingGeneration;
            fflogsResults = null;
            tomestoneResults = null;
            fflogsLoading = false;
            tomestoneLoading = false;
        }

        if (cfg.OnlyShowOverlayForHighEndDuties
            && !partyFinder.IsHighEndDuty
            && (partyFinder.CurrentDutyId > 0 || !string.IsNullOrEmpty(partyFinder.CurrentDutyName)))
        {
            OverlayWidgets.EmptyState(FontAwesomeIcon.Filter, "Not a high-end duty.");
            return;
        }

        var members = partyFinder.CurrentMembers;
        var dutyName = partyFinder.CurrentDutyName;

        OverlayWidgets.Header("Member Info", string.IsNullOrWhiteSpace(dutyName) ? null : dutyName);
        ImGui.Dummy(new Vector2(0f, M3.Space1));

        if (members.Count == 0)
        {
            OverlayWidgets.EmptyState(FontAwesomeIcon.Search, "No party finder listing selected.",
                "Open a PF detail window to see member info.");
            return;
        }

        var hasTomestone = cfg.EnableTomestoneIntegration && cfg.HasTomestoneKey() && HasMemberResults(members, tomestoneResults, tomestoneLoading);
        var hasFFLogs = cfg.EnableFFLogsIntegrationOverlay && cfg.HasFFLogsCredentials() && HasMemberResults(members, fflogsResults, fflogsLoading);

        if (OverlayWidgets.BeginMemberTable("##members_table", hasTomestone, hasFFLogs))
        {
            for (var i = 0; i < members.Count; i++)
            {
                DrawMemberRow(members[i], i, cfg, hasTomestone, hasFFLogs);
            }

            ImGui.EndTable();
        }

        if (cfg.EnableTomestoneIntegration || cfg.EnableFFLogsIntegrationOverlay)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            DrawLookupButtons(members, cfg);
        }

        lastWindowSize = ImGui.GetWindowSize();
    }

    private static bool HasMemberResults<T>(IReadOnlyList<PartyMemberInfo> members, ConcurrentDictionary<ulong, T?>? results, bool loading)
        where T : class
    {
        if (results == null || results.IsEmpty)
        {
            return false;
        }

        foreach (var member in members)
        {
            if (!member.IsPrivate && (member.IsResolved || !loading) && results.ContainsKey(member.ContentId))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateLookupReveal()
    {
        var partyFinder = plugin.PartyFinderManager;
        var cfg = Plugin.Configuration;
        var now = ImGui.GetTime();
        if (partyFinder.HasPendingMembers || partyFinder.ListingGeneration != lastListingGeneration
            || partyFinder.CurrentMembers.Count == 0 || (!cfg.EnableTomestoneIntegration && !cfg.EnableFFLogsIntegrationOverlay))
        {
            lookupRevealStart = null;
        }
        else if (drewResolvingButton)
        {
            lookupRevealStart = now;
        }

        lookupReveal = lookupRevealStart is { } start
            ? Math.Clamp((float)((now - start) / LookupRevealDuration), 0f, 1f)
            : 1f;
        if (lookupReveal < 1f)
        {
            ImGui.SetNextWindowSizeConstraints(new Vector2(lastWindowSize.X, 0f), new Vector2(lastWindowSize.X, float.MaxValue));
        }
    }

    private void DrawLookupButtons(IReadOnlyList<PartyMemberInfo> members, Configuration cfg)
    {
        const string resolvingLabel = "Resolving player names";
        const FontAwesomeIcon resolvingIcon = FontAwesomeIcon.HourglassHalf;
        var showTomestone = cfg.EnableTomestoneIntegration;
        var showFFLogs = cfg.EnableFFLogsIntegrationOverlay;
        var tomestone = OverlayWidgets.TomestoneLookupButton(cfg, tomestoneLoading);
        var fflogs = OverlayWidgets.FFLogsLookupButton(cfg, fflogsLoading);
        var tomestoneWidth = showTomestone ? M3Widgets.ButtonWidth(tomestone.Icon, tomestone.Label) : 0f;
        var fflogsWidth = showFFLogs ? M3Widgets.ButtonWidth(fflogs.Icon, fflogs.Label) : 0f;
        var gap = showTomestone && showFFLogs ? M3.Space2 : 0f;
        var servicesWidth = tomestoneWidth + gap + fflogsWidth;
        var resolvingWidth = M3Widgets.ButtonWidth(resolvingIcon, resolvingLabel);
        var rowWidth = MathF.Max(resolvingWidth, servicesWidth);
        var origin = ImGui.GetCursorScreenPos();
        var alpha = ImGui.GetStyle().Alpha;
        var resolving = plugin.PartyFinderManager.HasPendingMembers;
        var reveal = resolving ? 0f : lookupReveal * lookupReveal * (3f - (2f * lookupReveal));
        var travel = 1f - ((1f - reveal) * (1f - reveal) * (1f - reveal));
        var transitioning = lookupReveal < 1f;

        if (reveal < 1f)
        {
            using var opacity = ImRaii.PushStyle(ImGuiStyleVar.Alpha, alpha * (1f - reveal));
            M3Widgets.Button("##resolving_names", resolvingLabel, M3ButtonStyle.Tonal, resolvingIcon, resolvingWidth, enabled: false);
        }

        if (reveal > 0f)
        {
            using var disabled = ImRaii.Disabled(transitioning);
            using var opacity = ImRaii.PushStyle(ImGuiStyleVar.Alpha, alpha * reveal);
            if (showTomestone && DrawServiceButton("##ts_all", tomestone, tomestoneWidth, 0f))
            {
                tomestoneLoading = true;
                tomestoneResults = new ConcurrentDictionary<ulong, TomestoneCharacterInfo?>();
                _ = FetchTomestoneAsync([.. members], tomestoneResults);
            }

            if (showFFLogs && DrawServiceButton("##ff_all", fflogs, fflogsWidth, (tomestoneWidth + gap) * travel))
            {
                fflogsLoading = true;
                fflogsResults = new ConcurrentDictionary<ulong, EncounterParseResult?>();
                _ = FetchFFLogsAsync([.. members], fflogsResults);
            }
        }

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(rowWidth, M3Widgets.ButtonHeight));
        drewResolvingButton = resolving;

        bool DrawServiceButton(string id, OverlayWidgets.LookupButton button, float width, float offsetX)
        {
            ImGui.SetCursorScreenPos(origin + new Vector2(offsetX, 0f));
            return button.Draw(id, width, transitioning);
        }
    }

    private void DrawMemberRow(PartyMemberInfo member, int index, Configuration cfg, bool hasTomestone, bool hasFFLogs)
    {
        ImGui.TableNextRow();
        using var id = ImRaii.PushId(index);

        var isKnown = cfg.SpecialBorderColorForKnownPlayers
            && plugin.PartyFinderManager.IsKnownPlayer(member.Name, member.World);
        if (isKnown)
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.ColorConvertFloat4ToU32(cfg.KnownPlayerBorderColor with { W = 0.18f }));
        }

        ImGui.TableSetColumnIndex(0);

        if (cfg.ShowPartyJobIcons && !string.IsNullOrWhiteSpace(member.JobAbbreviation))
        {
            OverlayWidgets.JobIcon(member.JobAbbreviation);
            ImGui.SameLine();
        }

        ImGui.AlignTextToFramePadding();
        switch (member.NameState)
        {
            case MemberNameState.Private:
                ImGui.TextColored(OverlayWidgets.Muted, $"Private Player {index + 1}");
                ImGui.SameLine();
                M3Badge.Draw("Private", M3.Scheme.OnSurfaceVariant, "Adventure plate is hidden or unavailable");
                break;

            case MemberNameState.Unresolved:
                ImGui.TextUnformatted($"Unresolved Player {index + 1}");
                break;

            case MemberNameState.Pending:
                ImGui.TextUnformatted($"Player {index + 1}");
                break;

            default:
                OverlayWidgets.PlayerLink(
                    cfg.ShowResolvedPlayerNames ? $"{member.Name}@{member.World}" : $"Player {index + 1}",
                    member, isKnown ? cfg.KnownPlayerBorderColor : null);
                break;
        }

        if (plugin.BlacklistMonitor.IsBlacklisted(member.Name, member.World))
        {
            ImGui.SameLine();
            M3Badge.Draw("BL", M3.Scheme.Error, "On your blacklist");
        }

        if (hasTomestone)
        {
            ImGui.TableNextColumn();
            if (!member.IsPrivate && tomestoneResults != null)
            {
                if (tomestoneResults.TryGetValue(member.ContentId, out var tomestone))
                {
                    OverlayWidgets.TomestoneCell(tomestone);
                }
                else if (tomestoneLoading)
                {
                    OverlayWidgets.Pending();
                }
            }
        }

        if (hasFFLogs)
        {
            ImGui.TableNextColumn();
            if (!member.IsPrivate && fflogsResults != null)
            {
                if (fflogsResults.TryGetValue(member.ContentId, out var fflogs))
                {
                    OverlayWidgets.FFLogsCell(fflogs, member);
                }
                else if (fflogsLoading)
                {
                    OverlayWidgets.Pending();
                }
            }
        }
    }
}

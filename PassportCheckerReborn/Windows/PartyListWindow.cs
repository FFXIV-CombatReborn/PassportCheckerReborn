using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Component.GUI;
using PassportCheckerReborn.Config;
using PassportCheckerReborn.Integrations.FFLogs;
using PassportCheckerReborn.Integrations.Tomestone;
using PassportCheckerReborn.Players;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class PartyListWindow(Plugin plugin) : M3Window("Party Member Info##PFCheckerPartyList", LockedFlags)
{
    private const ImGuiWindowFlags FreeFlags = ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.AlwaysAutoResize;

    private const ImGuiWindowFlags LockedFlags = FreeFlags | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove;

    private static readonly string[] PartyListAddons = ["_PartyList", "_CrossWorldPartyList"];

    private static readonly ConfigSetting<bool> ShowSetting = ConfigSchema.Get<bool>(PartyListConfig.Node, nameof(PartyListConfig.Show));

    private readonly Plugin plugin = plugin;

    private IReadOnlyList<PartyMemberInfo> members = [];

    private Dictionary<int, EncounterParseResult?> fflogsResults = [];
    private Dictionary<int, TomestoneCharacterInfo?> tomestoneResults = [];
    private bool fflogsLoading;
    private bool tomestoneLoading;

    private int lookupSerial;
    private (int MembersVersion, string? TomestoneDuty, string? FFLogsDuty)? lookupContext;

    private int selectedDutyIndex;

    private Vector2 lastWindowSize = new(310, 200);

    public override unsafe bool DrawConditions()
    {
        return plugin.PartyMonitor.Members.Count > 0 || FindPartyListAddon() != null;
    }

    protected override void PreDrawThemed()
    {
        AllowPinning = false;
        AllowClickthrough = false;
        if (IsPinned || IsClickthrough)
        {
            IsPinned = false;
            IsClickthrough = false;
        }

        var position = Plugin.Configuration.PartyList.Position;
        if (position == PartyListOverlayPosition.Unbound)
        {
            Flags = FreeFlags;
            Position = null;
            return;
        }

        Flags = LockedFlags;
        PositionBeside(position);
    }

    private static unsafe AtkUnitBase* FindPartyListAddon()
    {
        foreach (var name in PartyListAddons)
        {
            var addonPtr = Plugin.GameGui.GetAddonByName(name, 1);
            if (!addonPtr.IsNull && ((AtkUnitBase*)addonPtr.Address)->IsVisible)
            {
                return (AtkUnitBase*)addonPtr.Address;
            }
        }

        return null;
    }

    private unsafe void PositionBeside(PartyListOverlayPosition position)
    {
        var addon = FindPartyListAddon();
        if (addon == null)
        {
            return;
        }

        var viewport = ImGui.GetMainViewport();
        var left = viewport.Pos.X + addon->X;
        var top = viewport.Pos.Y + addon->Y;

        switch (position)
        {
            case PartyListOverlayPosition.Left:
                var right = MathF.Min(MathF.Max(left - 10f, viewport.Pos.X + lastWindowSize.X), viewport.Pos.X + viewport.Size.X);
                ImGui.SetNextWindowPos(new Vector2(right, top), ImGuiCond.Always, new Vector2(1f, 0f));
                Position = null;
                break;

            case PartyListOverlayPosition.Right:
                Position = new Vector2(left + addon->GetScaledWidth(true) + 5f, top);
                break;

            case PartyListOverlayPosition.Above:
                Position = new Vector2(left, MathF.Max(top - lastWindowSize.Y - 5f, viewport.Pos.Y));
                break;

            case PartyListOverlayPosition.Below:
                Position = new Vector2(left, top + addon->GetScaledHeight(true) + 5f);
                break;
        }
    }

    public override void Draw()
    {
        var cfg = Plugin.Configuration;
        UpdateLookupContext();
        if (members.Count == 0)
        {
            OverlayWidgets.EmptyState(FontAwesomeIcon.HourglassHalf, "Waiting for party data…");
            return;
        }

        var dutyName = TomestoneDutyName;
        if (OverlayWidgets.PartyHeader(string.IsNullOrWhiteSpace(dutyName) ? null : dutyName,
                "Hide the party list overlay. Turn it back on in settings or with /pcrparty."))
        {
            Plugin.Settings.Set(ShowSetting, false);
            return;
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        DrawMemberTable(cfg);

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        if (OverlayWidgets.DutySelector("##party_duty_select", ref selectedDutyIndex, DutyNames))
        {
            UpdateLookupContext();
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        var (tomestone, fflogs) = OverlayWidgets.LookupButtons(cfg, tomestoneLoading, fflogsLoading);
        if (tomestone)
        {
            tomestoneResults.Clear();
            tomestoneLoading = true;
            _ = LookUpTomestoneAsync(members, TomestoneDutyName, lookupSerial);
        }

        if (fflogs)
        {
            fflogsResults.Clear();
            fflogsLoading = true;
            _ = LookUpFFLogsAsync(members, FFLogsDutyName, lookupSerial);
        }

        lastWindowSize = ImGui.GetWindowSize();
    }

    private void DrawMemberTable(Configuration cfg)
    {
        var hasTomestone = cfg.Tomestone.Enabled && cfg.Tomestone.HasKey && tomestoneResults.Count > 0;
        var hasFFLogs = cfg.FFLogs.Enabled && cfg.FFLogs.HasCredentials && fflogsResults.Count > 0;
        if (!OverlayWidgets.BeginMemberTable("##PartyMemberTable", hasTomestone, hasFFLogs))
        {
            return;
        }

        for (var i = 0; i < members.Count; i++)
        {
            DrawMemberRow(members[i], i, cfg, hasTomestone, hasFFLogs);
        }

        ImGui.EndTable();
    }

    private void DrawMemberRow(PartyMemberInfo member, int index, Configuration cfg, bool hasTomestone, bool hasFFLogs)
    {
        using var id = ImRaii.PushId(index);
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        if (cfg.Overlays.ShowJobIcons)
        {
            OverlayWidgets.JobIcon(member.JobAbbreviation);
            ImGui.SameLine();
        }

        if (string.IsNullOrEmpty(member.World))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(member.Name);
        }
        else
        {
            OverlayWidgets.PlayerLink($"{member.Name}@{member.World}", member);
        }

        if (hasTomestone)
        {
            ImGui.TableNextColumn();
            if (tomestoneResults.TryGetValue(index, out var tomestone))
            {
                OverlayWidgets.TomestoneCell(tomestone);
            }
        }

        if (hasFFLogs)
        {
            ImGui.TableNextColumn();
            if (fflogsResults.TryGetValue(index, out var fflogs))
            {
                OverlayWidgets.FFLogsCell(fflogs, member);
            }
        }
    }
}

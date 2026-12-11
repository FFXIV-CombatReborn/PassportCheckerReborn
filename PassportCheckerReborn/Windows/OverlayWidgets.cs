using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using PassportCheckerReborn.Players;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

internal static partial class OverlayWidgets
{
    private const ImGuiTableFlags TableFlags =
        ImGuiTableFlags.BordersInnerH |
        ImGuiTableFlags.SizingFixedFit;

    public static Vector4 Muted => M3.Alpha(M3.Scheme.OnSurfaceVariant, 0.85f);

    public static void Header(string title, string? subtitle)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var start = ImGui.GetCursorScreenPos();
        var iconBox = M3.FitText(28f, 5f);
        var lineGap = 1f * scale;

        Vector2 titleSize;
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            titleSize = ImGui.CalcTextSize(title);
        }

        var subtitleSize = string.IsNullOrEmpty(subtitle) ? Vector2.Zero : ImGui.CalcTextSize(subtitle);
        var textHeight = titleSize.Y + (subtitleSize.Y > 0f ? lineGap + subtitleSize.Y : 0f);
        var height = MathF.Max(iconBox, textHeight);
        var textX = start.X + iconBox + M3.Space2;

        ImGui.Dummy(new Vector2(textX - start.X + MathF.Max(titleSize.X, subtitleSize.X), height));

        var drawList = ImGui.GetWindowDrawList();
        var center = new Vector2(start.X + (iconBox * 0.5f), start.Y + (height * 0.5f));
        var half = new Vector2(iconBox * 0.5f);
        M3Brand.DrawLogo(drawList, center - half, iconBox);

        var textY = start.Y + ((height - textHeight) * 0.5f);
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            drawList.AddText(new Vector2(textX, textY), M3.U32(s.OnSurface), title);
        }

        if (subtitleSize.Y > 0f)
        {
            drawList.AddText(new Vector2(textX, textY + titleSize.Y + lineGap), M3.U32(Muted), subtitle);
        }
    }

    public static void EmptyState(FontAwesomeIcon icon, string message, string? detail = null)
    {
        LeadingIcon(icon);
        using var group = ImRaii.Group();
        ImGui.TextUnformatted(message);

        if (!string.IsNullOrEmpty(detail))
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, Muted);
            ImGui.TextUnformatted(detail);
        }
    }

    public static bool PartyHeader(string? dutyName, string? hideTooltip = null)
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        Header("Party Members", dutyName);
        var top = ImGui.GetItemRectMin().Y;
        var bottom = ImGui.GetItemRectMax().Y;
        var diameter = M3.FitText(26f, 4f);
        ImGui.SameLine(0f, M3.Space2);
        var minimumX = ImGui.GetCursorScreenPos().X;
        ImGui.SetCursorScreenPos(new Vector2(MathF.Max(minimumX, right - diameter), (top + bottom - diameter) * 0.5f));
        var clicked = M3Widgets.IconButton("##hide_party_overlay", FontAwesomeIcon.EyeSlash, hideTooltip, diameter: diameter);
        ImGuiP.GetCurrentWindow().DC.CursorMaxPos.X = minimumX + diameter;
        return clicked;
    }

    public static bool DutySelector(string id, ref int dutyIndex, IReadOnlyList<string> duties)
    {
        const string label = "Duty";
        var origin = ImGui.GetCursorScreenPos();
        var labelSize = ImGui.CalcTextSize(label);
        var labelY = origin.Y + (M3Widgets.ComboHeight - labelSize.Y) * 0.5f;
        ImGui.GetWindowDrawList().AddText(new Vector2(origin.X, labelY), M3.U32(Muted), label);
        ImGui.SetCursorScreenPos(origin + new Vector2(labelSize.X + M3.Space2, 0f));
        return M3Widgets.Combo(id, ref dutyIndex, duties, 320f * M3.Scale);
    }

    public readonly record struct LookupButton(string Label, FontAwesomeIcon Icon, bool Enabled, string Tooltip)
    {
        public bool Draw(string id, float? width = null, bool transitioning = false)
        {
            return M3Widgets.Button(id, Label, M3ButtonStyle.Tonal, Icon, width, Enabled, transitioning ? null : Tooltip);
        }
    }

    public static LookupButton TomestoneLookupButton(Configuration cfg, bool loading) =>
        CreateLookupButton("Tomestone", cfg.HasTomestoneKey(), "Tomestone API Key Needed", loading,
            "Add your Tomestone API key in Settings → Tomestone.");

    public static LookupButton FFLogsLookupButton(Configuration cfg, bool loading) =>
        CreateLookupButton("FFLogs", cfg.HasFFLogsCredentials(), "FFLogs API Key Needed", loading,
            "Add your FFLogs API client in Settings → FFLogs.");

    public static (bool Tomestone, bool FFLogs) LookupButtons(Configuration cfg, bool tomestoneLoading = false, bool fflogsLoading = false)
    {
        var tomestone = cfg.EnableTomestoneIntegration && TomestoneLookupButton(cfg, tomestoneLoading).Draw("##ts_all");
        if (cfg.EnableTomestoneIntegration && cfg.EnableFFLogsIntegrationOverlay)
        {
            ImGui.SameLine(0f, M3.Space2);
        }

        var fflogs = cfg.EnableFFLogsIntegrationOverlay && FFLogsLookupButton(cfg, fflogsLoading).Draw("##ff_all");
        return (tomestone, fflogs);
    }

    private static LookupButton CreateLookupButton(string name, bool configured, string unconfiguredLabel, bool loading, string unconfiguredTooltip)
    {
        return !configured ? new(unconfiguredLabel, FontAwesomeIcon.Key, false, unconfiguredTooltip)
            : loading ? new(name, FontAwesomeIcon.HourglassHalf, false, $"Looking up {name} data for all players…")
            : new(name, FontAwesomeIcon.Search, true, $"Look up {name} data for all players");
    }

    private static void LeadingIcon(FontAwesomeIcon icon)
    {
        var start = ImGui.GetCursorScreenPos();
        var iconSize = M3Draw.MeasureIcon(icon);
        M3Draw.Icon(ImGui.GetWindowDrawList(), icon,
            new Vector2(start.X, start.Y + ((ImGui.GetTextLineHeight() - iconSize.Y) * 0.5f)), Muted);

        ImGui.SetCursorScreenPos(new Vector2(start.X + iconSize.X + M3.Space2, start.Y));
    }

    public static bool BeginMemberTable(string id, bool hasTomestone, bool hasFFLogs)
    {
        ReadOnlySpan<string?> columns = ["Player", hasTomestone ? "Tomestone" : null, hasFFLogs ? "FFLogs" : null];
        if (!ImGui.BeginTable(id, 1 + (hasTomestone ? 1 : 0) + (hasFFLogs ? 1 : 0), TableFlags))
        {
            return false;
        }

        foreach (var column in columns)
        {
            if (column != null)
            {
                ImGui.TableSetupColumn(column, ImGuiTableColumnFlags.WidthFixed);
            }
        }

        ImGui.TableNextRow();
        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(ImGuiCol.TableHeaderBg));
        using var font = ImRaii.PushFont(M3.LabelSmall);
        using var color = ImRaii.PushColor(ImGuiCol.Text, Muted);
        foreach (var column in columns)
        {
            if (column != null)
            {
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(column.ToUpperInvariant());
            }
        }

        return true;
    }

    public static void JobIcon(string jobAbbreviation)
    {
        if (Jobs.GetIconId(jobAbbreviation) is { } iconId && GetIconTexture(iconId) is { } texture)
        {
            ImGui.Image(texture.Handle, new Vector2(ImGui.GetFrameHeight()));
            return;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(M3.Scheme.Tertiary, string.IsNullOrWhiteSpace(jobAbbreviation) ? "?" : jobAbbreviation);
    }

    public static void PlayerLink(string text, PartyMemberInfo member, Vector4? color = null)
    {
        var tone = color ?? M3.Scheme.OnSurface;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(tone, text);

        if (ImGui.IsItemHovered())
        {
            var scale = M3.Scale;
            var min = ImGui.GetItemRectMin();
            var max = ImGui.GetItemRectMax();
            ImGui.GetWindowDrawList().AddLine(
                new Vector2(min.X, max.Y - (1f * scale)),
                new Vector2(max.X, max.Y - (1f * scale)),
                M3.U32(tone, 0.8f), 1f * scale);
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            M3Tooltip.Show("Open on Tomestone.gg");
        }

        if (ImGui.IsItemClicked())
        {
            Util.OpenLink($"https://tomestone.gg/character-name/{Uri.EscapeDataString(member.World)}/{Uri.EscapeDataString(member.Name)}");
        }
    }

    public static void Pending()
    {
        ImGui.AlignTextToFramePadding();
        MutedText("…");
    }

    private static void InlineIcon(IDalamudTextureWrap texture)
    {
        var frameHeight = ImGui.GetFrameHeight();
        var lineHeight = ImGui.GetTextLineHeight();
        ImGui.Dummy(new Vector2(lineHeight, frameHeight));

        var min = ImGui.GetItemRectMin() + new Vector2(0f, (frameHeight - lineHeight) * 0.5f);
        ImGui.GetWindowDrawList().AddImage(texture.Handle, min, min + new Vector2(lineHeight));
    }

    private static void MutedText(string text)
    {
        ImGui.TextColored(Muted, text);
    }

    private static IDalamudTextureWrap? GetIconTexture(uint iconId)
    {
        return Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrDefault();
    }
}

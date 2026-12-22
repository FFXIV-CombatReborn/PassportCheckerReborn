using PassportCheckerReborn.Integrations.Tomestone;

namespace PassportCheckerReborn.Windows;

internal static partial class OverlayWidgets
{
    public static void TomestoneCell(TomestoneCharacterInfo? info)
    {
        var s = M3.Scheme;
        ImGui.AlignTextToFramePadding();

        if (info == null)
        {
            MutedText("Character Unavailable");
            return;
        }

        if (info.NotFound)
        {
            MutedText("Character Not Found");
            return;
        }

        if (info.TotalClears > 0)
        {
            ImGui.TextColored(M3.TextColor(s.Success), string.IsNullOrWhiteSpace(info.CompletionWeek) ? "Cleared" : $"Cleared ({info.CompletionWeek})");

            if (info.BestPercent.HasValue)
            {
                ImGui.SameLine();
                ImGui.TextColored(M3.TextColor(s.Success), $"Best: {info.BestPercent:F0}%");
            }
        }
        else if (!string.IsNullOrWhiteSpace(info.ProgPoint))
        {
            ImGui.TextColored(M3.TextColor(s.Warning), string.IsNullOrWhiteSpace(info.DisplayPercent) ? info.ProgPoint : $"{info.ProgPoint} ({info.DisplayPercent})");
        }
        else if (info.BestPercent.HasValue)
        {
            ImGui.TextColored(M3.TextColor(s.Warning), $"Best: {info.BestPercent:F0}%");
        }
        else if (info.ActivityHidden)
        {
            MutedText("Activity Hidden");
            return;
        }
        else if (info.LookupFailed)
        {
            MutedText("Lookup Failed");
            return;
        }
        else
        {
            MutedText("No Logs");
            return;
        }

        if (info.LookupFailed)
        {
            ImGui.SameLine();
            MutedText("Partial");
        }
    }
}

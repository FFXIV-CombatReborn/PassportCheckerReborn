using System;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PassportCheckerReborn.Integrations.Tomestone;

internal static partial class TomestoneParser
{
    private static readonly string[] EncounterCategories = ["savage", "ultimate", "extremes", "criterion", "chaotic", "quantum"];
    private const int GraphPageSize = 1_000;
    private const int PreviewLength = 2_000;
    private static readonly string[] ActivityPath = ["activity", "activities", "activities", "paginator"];

    [GeneratedRegex(@"[^a-z0-9\s-]")]
    private static partial Regex SlugStripRegex();

    public static bool ParseGraphPage(JsonElement root, TomestoneCharacterInfo info, ref double longest, ref string? previousPage)
    {
        if (!(root.TryGetPath(out var graph, "data", "graph") || root.TryGetPath(out graph, "graph"))
            || graph.ValueKind != JsonValueKind.Array)
        {
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() == 0)
            {
                return false;
            }

            var progPoint = ParseDirectProgPoint(root) ?? throw new JsonException($"Unrecognized Tomestone progression graph: {Preview(root)}");
            info.ProgPoint ??= progPoint;
            return false;
        }

        var hasNextPage = graph.GetArrayLength() == GraphPageSize;
        if (hasNextPage)
        {
            CheckPageAdvanced(graph, ref previousPage);
        }

        foreach (var point in graph.EnumerateArray())
        {
            if (point.GetNumberOrNull("duration") is not { } duration || duration <= longest)
            {
                continue;
            }

            longest = duration;
            if (point.TryGetPath(out var mechanicEl, "mechanic"))
            {
                info.ProgPoint = FormatMechanic(mechanicEl) ?? info.ProgPoint;
            }
        }

        return hasNextPage;
    }

    public static bool ParseActivityPage(JsonElement root, TomestoneCharacterInfo info, int page, ref string? previousPage)
    {
        var paginator = root.TryGetPath(out var nested, ActivityPath) || root.TryGetPath(out nested, "data", "paginator") ? nested : root;
        if (TryGetActivityArray(paginator, out var array))
        {
            if (!HasRecognizedEntries(array))
            {
                throw new JsonException($"Unrecognized Tomestone activity entries: {Preview(array)}");
            }

            var hasNextPage = HasNextActivityPage(paginator, page) ?? (array.GetArrayLength() > 0);
            if (hasNextPage)
            {
                CheckPageAdvanced(paginator, ref previousPage);
            }

            ParseActivityArray(info, array);
            return hasNextPage;
        }

        var clears = root.GetNumberOrNull("clears") ?? root.GetNumberOrNull("killsCount");
        var bestPercent = root.GetNumberOrNull("bestPercent");
        if (clears is null && bestPercent is null)
        {
            if (IsEmptyActivity(root))
            {
                return false;
            }

            throw new JsonException($"Unrecognized Tomestone activity response: {Preview(root)}");
        }

        AddActivityTotals(info, (int)(clears ?? 0), bestPercent);
        return false;
    }

    private static bool IsEmptyActivity(JsonElement root)
    {
        var element = root;
        foreach (var name in ActivityPath)
        {
            if (IsNullOrEmpty(element))
            {
                return true;
            }

            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return false;
            }
        }

        return IsNullOrEmpty(element);
    }

    private static bool IsNullOrEmpty(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Null
            || element.ValueKind == JsonValueKind.Object && element.GetPropertyCount() == 0
            || element.ValueKind == JsonValueKind.Array && element.GetArrayLength() == 0;
    }

    private static bool HasRecognizedEntries(JsonElement array)
    {
        if (array.GetArrayLength() == 0)
        {
            return true;
        }

        foreach (var entry in array.EnumerateArray())
        {
            var activity = entry.TryGetPath(out var nested, "activity") ? nested : entry;
            if (activity.ValueKind == JsonValueKind.Object
                && (activity.TryGetProperty("killsCount", out _) || activity.TryGetProperty("bestPercent", out _)))
            {
                return true;
            }
        }

        return false;
    }

    private static string Preview(JsonElement root)
    {
        var text = JsonSerializer.Serialize(root);
        return text.Length > PreviewLength ? text[..PreviewLength] : text;
    }

    private static bool TryGetActivityArray(JsonElement root, out JsonElement array)
    {
        array = root;
        return root.ValueKind == JsonValueKind.Array
            || (root.TryGetPath(out array, "results") || root.TryGetPath(out array, "data"))
            && array.ValueKind == JsonValueKind.Array;
    }

    private static bool? HasNextActivityPage(JsonElement paginator, int page)
    {
        if (paginator.TryGetPath(out var hasNext, "hasNextPage") && hasNext.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return hasNext.GetBoolean();
        }

        var lastPage = paginator.GetNumberOrNull("last_page");
        if (lastPage is null && paginator.TryGetPath(out var meta, "meta"))
        {
            lastPage = meta.GetNumberOrNull("last_page");
        }

        if (lastPage.HasValue)
        {
            return page < lastPage;
        }

        if (paginator.ValueKind == JsonValueKind.Object && paginator.TryGetProperty("next_page_url", out var next))
        {
            return next.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(next.GetString());
        }

        return null;
    }

    private static void CheckPageAdvanced(JsonElement array, ref string? previousPage)
    {
        var page = array.GetRawText();
        if (page == previousPage)
        {
            throw new JsonException("Tomestone returned the same data for consecutive pages.");
        }

        previousPage = page;
    }

    public static void ParseProfileEncounters(
        TomestoneCharacterInfo info, JsonElement root, string dutyName, TomestoneEncounterParams? encounter)
    {
        if (!root.TryGetPath(out var encounters, "encounters"))
        {
            return;
        }

        foreach (var category in EncounterCategories)
        {
            if (!encounters.TryGetPath(out var groups, category) || groups.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var group in groups.EnumerateArray())
            {
                if (!group.TryGetPath(out var nested, "encounters") || nested.ValueKind != JsonValueKind.Array)
                {
                    if (MatchesEncounter(group, dutyName, encounter))
                    {
                        ExtractEncounterData(info, group);
                        return;
                    }

                    continue;
                }

                foreach (var candidate in nested.EnumerateArray())
                {
                    if (MatchesEncounter(candidate, dutyName, encounter))
                    {
                        ExtractEncounterData(info, candidate);
                        return;
                    }
                }
            }
        }
    }

    private static string? ParseDirectProgPoint(JsonElement root)
    {
        if (root.TryGetPath(out var percent, "percent") || root.TryGetPath(out percent, "bestPercent"))
        {
            return percent.ToString();
        }

        return root.GetStringOrNull("progPoint") ?? root.GetStringOrNull("prog_point");
    }

    private static string? FormatMechanic(JsonElement mechanic)
    {
        var name = mechanic.GetStringOrNull("name");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var number = (int)(mechanic.GetNumberOrNull("number") ?? 0);
        return number > 1 ? $"{name} #{number}" : name;
    }

    private static void ParseActivityArray(TomestoneCharacterInfo info, JsonElement array)
    {
        var totalKills = 0;
        double? bestPercent = null;

        foreach (var entry in array.EnumerateArray())
        {
            var activity = entry.TryGetPath(out var nested, "activity") ? nested : entry;

            if (activity.GetNumberOrNull("killsCount") is { } kills and > 0)
            {
                totalKills += (int)kills;
            }

            if (activity.TryGetPath(out var bestEl, "bestPercent")
                && ReadPercent(bestEl) is { } percent
                && (bestPercent is null || percent > bestPercent))
            {
                bestPercent = percent;
            }
        }

        AddActivityTotals(info, totalKills, bestPercent);
    }

    private static void AddActivityTotals(TomestoneCharacterInfo info, int totalKills, double? bestPercent)
    {
        if (totalKills > 0)
        {
            info.TotalClears = (info.TotalClears ?? 0) + totalKills;
        }

        if (bestPercent.HasValue && (!info.BestPercent.HasValue || bestPercent > info.BestPercent))
        {
            info.BestPercent = bestPercent;
        }
    }

    private static double? ReadPercent(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String when double.TryParse(element.GetString()?.TrimEnd('%'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static bool MatchesEncounter(JsonElement candidate, string dutyName, TomestoneEncounterParams? encounter)
    {
        var zoneName = candidate.GetStringOrNull("zoneName");
        if (encounter == null)
        {
            return string.Equals(zoneName, dutyName, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(Slugify(zoneName), encounter.Encounter, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Slugify(candidate.GetStringOrNull("name")), encounter.Encounter, StringComparison.OrdinalIgnoreCase);
    }

    private static void ExtractEncounterData(TomestoneCharacterInfo info, JsonElement encounter)
    {
        if ((encounter.TryGetPath(out var clear, "activity") || encounter.TryGetPath(out clear, "achievement"))
            && clear.ValueKind == JsonValueKind.Object)
        {
            info.TotalClears = 1;

            var week = clear.GetStringOrNull("completionWeek");
            if (!string.IsNullOrWhiteSpace(week))
            {
                info.CompletionWeek = week;
            }
        }

        if (!encounter.TryGetPath(out var progression, "progression"))
        {
            return;
        }

        if (progression.TryGetPath(out var mechanicEl, "mechanic") && FormatMechanic(mechanicEl) is { } mechanic)
        {
            info.ProgPoint = mechanic;
        }

        var display = progression.GetStringOrNull("displayPercent");
        if (!string.IsNullOrWhiteSpace(display))
        {
            info.DisplayPercent = display;
        }

        if (string.IsNullOrWhiteSpace(info.ProgPoint) && progression.TryGetPath(out var percent, "percent"))
        {
            info.ProgPoint = percent.ToString();
        }
    }

    private static string Slugify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var stripped = SlugStripRegex().Replace(text.Trim().ToLowerInvariant(), string.Empty);
        return string.Join("-", stripped.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

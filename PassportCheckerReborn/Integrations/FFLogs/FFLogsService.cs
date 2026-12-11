using PassportCheckerReborn.Players;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PassportCheckerReborn.Integrations.FFLogs;

public sealed class FFLogsService : IDisposable
{
    private const string ApiUrl = "https://www.fflogs.com/api/v2/client";
    private const int MaxConcurrentRequests = 3;

    private static readonly TimeSpan ResultLifetime = TimeSpan.FromMinutes(5);

    private readonly ApiHttpClient http = new(MaxConcurrentRequests);
    private readonly FFLogsTokenProvider tokens;

    private readonly ExpiringCache<(string Name, string World, string Job, int Primary, int? Secondary), EncounterParseResult> encounterCache = new(ResultLifetime);
    private readonly ExpiringCache<(string Name, string World), EncounterParseResult> averageCache = new(ResultLifetime);

    public FFLogsService()
    {
        tokens = new FFLogsTokenProvider(http);
    }

    public void Dispose()
    {
        http.Dispose();
    }

    public Task<bool> TestCredentialsAsync(string clientId, string clientSecret)
    {
        return tokens.TestCredentialsAsync(clientId, clientSecret);
    }

    public async Task<Dictionary<int, EncounterParseResult>> GetOverallParsesAsync(IReadOnlyList<PartyMemberInfo> members)
    {
        var indices = new int[members.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i;
        }

        var averages = await GetZoneAveragesAsync(members, indices);
        var results = new Dictionary<int, EncounterParseResult>();
        for (var i = 0; i < members.Count; i++)
        {
            results[i] = averages.GetValueOrDefault(i, EncounterParseResult.NoLogs);
        }

        return results;
    }

    public async Task<Dictionary<int, double?>> GetOverallAveragesAsync(IReadOnlyList<PartyMemberInfo> members, IEnumerable<int> indices)
    {
        var averages = await GetZoneAveragesAsync(members, indices);
        var results = new Dictionary<int, double?>(averages.Count);
        foreach (var pair in averages)
        {
            results[pair.Key] = pair.Value.BestParse;
        }

        return results;
    }

    public async Task<Dictionary<int, EncounterParseResult>> GetEncounterDataAsync(
        IReadOnlyList<PartyMemberInfo> members, (int Primary, int? Secondary) encounterIds)
    {
        var results = new Dictionary<int, EncounterParseResult>();
        var pending = new List<int>();
        for (var i = 0; i < members.Count; i++)
        {
            if (encounterCache.TryGet(EncounterKey(members[i], encounterIds), out var cached))
            {
                results[i] = cached;
            }
            else
            {
                results[i] = members[i].IsResolved ? EncounterParseResult.Failed : EncounterParseResult.NoLogs;
                pending.Add(i);
            }
        }

        int[] ids = encounterIds.Secondary is { } secondary ? [encounterIds.Primary, secondary] : [encounterIds.Primary];
        try
        {
            foreach (var (i, parts) in await FetchEncounterResultsAsync(members, pending, ids))
            {
                var phase1 = parts[0];
                results[i] = parts.Length == 1 || phase1.CharacterNotFound ? phase1 : Combine(phase1, parts[1]);
                if (!results[i].LookupFailed)
                {
                    encounterCache.Set(EncounterKey(members[i], encounterIds), results[i]);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[FFLogsService] Failed to parse encounter rankings response.");
        }

        return results;
    }

    private async Task<JsonDocument?> QueryAsync(string graphqlQuery)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { query = graphqlQuery });
            using var response = await SendQueryAsync(body);
            if (response is null)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                Plugin.Log.Warning($"[FFLogsService] GraphQL request failed: {(int)response.StatusCode}");
                return null;
            }

            var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var hasErrors = doc.RootElement.TryGetPath(out var errors, "errors");
            if (doc.RootElement.TryGetPath(out _, "data"))
            {
                if (hasErrors)
                {
                    Plugin.Log.Debug($"[FFLogsService] GraphQL errors: {errors.GetRawText()}");
                }

                return doc;
            }

            Plugin.Log.Warning($"[FFLogsService] GraphQL query returned no data: {(hasErrors ? errors.GetRawText() : "no errors given")}");
            doc.Dispose();
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[FFLogsService] Exception during GraphQL request.");
            return null;
        }
    }

    private async Task<HttpResponseMessage?> SendQueryAsync(string body)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var token = await tokens.GetTokenAsync();
            if (token is null)
            {
                return null;
            }

            var response = await http.SendAsync(() => new HttpRequestMessage(HttpMethod.Post, ApiUrl)
            {
                Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });

            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                return response;
            }

            tokens.Invalidate(token);
            if (attempt == 1)
            {
                return response;
            }

            response.Dispose();
        }

        return null;
    }

    private static bool HasFieldError(JsonElement root, params ReadOnlySpan<string> fieldPath)
    {
        if (!root.TryGetPath(out var errors, "errors") || errors.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var error in errors.EnumerateArray())
        {
            if (!error.TryGetPath(out var path, "path") || path.ValueKind != JsonValueKind.Array)
            {
                return true;
            }

            var length = Math.Min(path.GetArrayLength(), fieldPath.Length);
            var i = 0;
            while (i < length && path[i].ValueKind == JsonValueKind.String && path[i].ValueEquals(fieldPath[i]))
            {
                i++;
            }

            if (i == length)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<Dictionary<int, EncounterParseResult>> GetZoneAveragesAsync(IReadOnlyList<PartyMemberInfo> members, IEnumerable<int> indices)
    {
        var results = new Dictionary<int, EncounterParseResult>();
        var pending = new List<int>();
        foreach (var i in indices)
        {
            if (averageCache.TryGet((members[i].Name, members[i].World), out var cached))
            {
                results[i] = cached;
            }
            else
            {
                pending.Add(i);
            }
        }

        var selectors = FFLogsQuery.BuildCharacterSelectors(members, pending);
        if (selectors.Count == 0)
        {
            return results;
        }

        foreach (var i in selectors.Keys)
        {
            results[i] = EncounterParseResult.Failed;
        }

        try
        {
            using var doc = await QueryAsync(FFLogsQuery.BuildCharacterQuery(selectors, "zoneRankings"));
            if (doc is null || !doc.RootElement.TryGetPath(out var characters, "data", "characterData"))
            {
                return results;
            }

            foreach (var i in selectors.Keys)
            {
                var alias = $"p{i}";
                EncounterParseResult standing;
                if (characters.TryGetPath(out var rankings, alias, "zoneRankings"))
                {
                    var average = rankings.GetNumberOrNull("bestPerformanceAverage") ?? rankings.GetNumberOrNull("medianPerformanceAverage");
                    standing = new EncounterParseResult(average.HasValue, false, 0, average, null, null);
                }
                else if (HasFieldError(doc.RootElement, "characterData", alias, "zoneRankings"))
                {
                    continue;
                }
                else
                {
                    standing = characters.TryGetPath(out _, alias) ? EncounterParseResult.NoLogs : EncounterParseResult.NotFound;
                }

                results[i] = standing;
                averageCache.Set((members[i].Name, members[i].World), standing);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[FFLogsService] Failed to parse zone rankings response.");
        }

        return results;
    }

    private static (string, string, string, int, int?) EncounterKey(PartyMemberInfo member, (int Primary, int? Secondary) encounterIds)
    {
        return (member.Name, member.World, member.JobAbbreviation, encounterIds.Primary, encounterIds.Secondary);
    }

    private static EncounterParseResult Combine(EncounterParseResult phase1, EncounterParseResult phase2)
    {
        var best = phase2 is { HasData: true, TotalKills: > 0 } ? phase2
            : phase1 is { HasData: true, TotalKills: > 0 } ? phase1
            : phase2;

        var currentJobBest = phase1.CurrentJobBestParse.HasValue && phase2.CurrentJobBestParse.HasValue
            ? Math.Max(phase1.CurrentJobBestParse.Value, phase2.CurrentJobBestParse.Value)
            : phase2.CurrentJobBestParse ?? phase1.CurrentJobBestParse;

        var fullClears = Math.Min(phase1.TotalKills, phase2.TotalKills);
        return new EncounterParseResult(phase1.HasData || phase2.HasData, true, fullClears, best.BestParse, null, null)
        {
            Phase1BestParse = phase1.BestParse,
            Phase2BestParse = phase2.BestParse,
            Phase1LowestBossHpPct = phase1.LowestBossHpPct,
            Phase2LowestBossHpPct = phase2.LowestBossHpPct,
            Phase1TotalKills = phase1.TotalKills,
            Phase2TotalKills = phase2.TotalKills,
            LookupFailed = phase1.LookupFailed || phase2.LookupFailed,
            Phase1LookupFailed = phase1.LookupFailed,
            Phase2LookupFailed = phase2.LookupFailed,
            CurrentJobBestParse = currentJobBest,
            BestParseJobAbbreviation = best.BestParseJobAbbreviation,
            BestParseJobIconId = best.BestParseJobIconId,
        };
    }

    private async Task<Dictionary<int, EncounterParseResult[]>> FetchEncounterResultsAsync(
        IReadOnlyList<PartyMemberInfo> members, IEnumerable<int> indices, int[] encounterIds)
    {
        var results = new Dictionary<int, EncounterParseResult[]>();
        var selectors = FFLogsQuery.BuildCharacterSelectors(members, indices);
        if (selectors.Count == 0)
        {
            return results;
        }

        var fields = new StringBuilder();
        for (var e = 0; e < encounterIds.Length; e++)
        {
            if (e > 0)
            {
                fields.Append(' ');
            }

            fields.Append($"e{e}: encounterRankings({FFLogsQuery.EncounterArguments(encounterIds[e])})");
        }

        using var doc = await QueryAsync(FFLogsQuery.BuildCharacterQuery(selectors, fields.ToString()));
        if (doc is null || !doc.RootElement.TryGetPath(out var characters, "data", "characterData"))
        {
            return results;
        }

        var noKills = new List<(int Member, int Encounter)>();
        foreach (var i in selectors.Keys)
        {
            var alias = $"p{i}";
            var parts = results[i] = new EncounterParseResult[encounterIds.Length];
            if (!characters.TryGetPath(out var character, alias))
            {
                Array.Fill(parts, HasFieldError(doc.RootElement, "characterData", alias)
                    ? EncounterParseResult.Failed : EncounterParseResult.NotFound);
                continue;
            }

            for (var e = 0; e < encounterIds.Length; e++)
            {
                parts[e] = EncounterParseResult.NoLogs;
                var field = $"e{e}";
                if (!character.TryGetPath(out var rankings, field))
                {
                    if (HasFieldError(doc.RootElement, "characterData", alias, field))
                    {
                        parts[e] = EncounterParseResult.Failed;
                    }

                    continue;
                }

                var totalKills = (int)(rankings.GetNumberOrNull("totalKills") ?? 0);
                if (totalKills > 0)
                {
                    parts[e] = ParseRankings(rankings, totalKills, members[i].JobAbbreviation);
                }
                else
                {
                    noKills.Add((i, e));
                }
            }
        }

        if (noKills.Count > 0)
        {
            var (lowest, failures) = await FetchLowestFightPercentAsync(members, noKills, encounterIds);
            foreach (var (i, e) in noKills)
            {
                var failed = failures.Contains((i, e));
                results[i][e] = lowest.TryGetValue((i, e), out var percent)
                    ? new EncounterParseResult(true, true, 0, null, percent, null) { LookupFailed = failed }
                    : failed ? EncounterParseResult.Failed : EncounterParseResult.NoLogs;
            }
        }

        return results;
    }

    private static EncounterParseResult ParseRankings(JsonElement rankings, int totalKills, string jobAbbreviation)
    {
        double? bestParse = null;
        string? bestSpec = null;
        double? currentJobBest = null;
        var currentSpec = Jobs.GetFFLogsSpec(jobAbbreviation);

        if (rankings.TryGetPath(out var ranks, "ranks") && ranks.ValueKind == JsonValueKind.Array)
        {
            foreach (var rank in ranks.EnumerateArray())
            {
                if (rank.GetNumberOrNull("rankPercent") is not { } percent)
                {
                    continue;
                }

                var spec = rank.GetStringOrNull("spec");
                if (bestParse is null || percent > bestParse)
                {
                    bestParse = percent;
                    bestSpec = spec;
                }

                if (currentSpec != null
                    && string.Equals(spec, currentSpec, StringComparison.OrdinalIgnoreCase)
                    && (currentJobBest is null || percent > currentJobBest))
                {
                    currentJobBest = percent;
                }
            }
        }

        var bestJob = Jobs.FromFFLogsSpec(bestSpec);
        return new EncounterParseResult(true, true, totalKills, bestParse, null, null)
        {
            CurrentJobBestParse = currentJobBest,
            BestParseJobAbbreviation = bestJob,
            BestParseJobIconId = Jobs.GetIconId(bestJob),
        };
    }

    private async Task<(Dictionary<(int Member, int Encounter), double> Lowest, HashSet<(int Member, int Encounter)> Failures)> FetchLowestFightPercentAsync(
        IReadOnlyList<PartyMemberInfo> members, List<(int Member, int Encounter)> noKills, int[] encounterIds)
    {
        var lowest = new Dictionary<(int Member, int Encounter), double>();
        var failures = new HashSet<(int Member, int Encounter)>();

        var memberIndices = new HashSet<int>();
        foreach (var (member, _) in noKills)
        {
            memberIndices.Add(member);
        }

        var selectors = FFLogsQuery.BuildCharacterSelectors(members, memberIndices);
        using var reportsDoc = await QueryAsync(FFLogsQuery.BuildCharacterQuery(selectors, "recentReports(limit: 10) { data { code } }"));
        if (reportsDoc is null || !reportsDoc.RootElement.TryGetPath(out var characters, "data", "characterData"))
        {
            failures.UnionWith(noKills);
            return (lowest, failures);
        }

        var failedMembers = new HashSet<int>();
        var playersByReport = new Dictionary<string, List<int>>();
        foreach (var i in selectors.Keys)
        {
            var alias = $"p{i}";
            if (HasFieldError(reportsDoc.RootElement, "characterData", alias, "recentReports"))
            {
                failedMembers.Add(i);
            }

            if (!characters.TryGetPath(out var reports, alias, "recentReports", "data") || reports.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var report in reports.EnumerateArray())
            {
                if (report.GetStringOrNull("code") is not { Length: > 0 } code)
                {
                    continue;
                }

                if (!playersByReport.TryGetValue(code, out var players))
                {
                    playersByReport[code] = players = [];
                }

                players.Add(i);
            }
        }

        foreach (var pair in noKills)
        {
            if (failedMembers.Contains(pair.Member))
            {
                failures.Add(pair);
            }
        }

        if (playersByReport.Count == 0)
        {
            return (lowest, failures);
        }

        var wanted = new HashSet<int>();
        foreach (var (_, encounter) in noKills)
        {
            wanted.Add(encounter);
        }

        var fightFields = new StringBuilder();
        foreach (var e in wanted)
        {
            fightFields.Append($"f{e}: fights({FFLogsQuery.EncounterArguments(encounterIds[e])}, killType: Wipes, translate: false) {{ fightPercentage friendlyPlayers }} ");
        }

        var reportCodes = new List<string>(playersByReport.Keys);
        var reportQuery = new StringBuilder();
        for (var r = 0; r < reportCodes.Count; r++)
        {
            reportQuery.Append($@"r{r}: report(code: ""{FFLogsQuery.EscapeGraphQL(reportCodes[r])}"") {{ {fightFields}actors: masterData {{ actors(type: ""Player"") {{ id name server }} }} }} ");
        }

        using var fightsDoc = await QueryAsync($"{{ reportData {{ {reportQuery} }} }}");
        if (fightsDoc is null || !fightsDoc.RootElement.TryGetPath(out var reportData, "data", "reportData"))
        {
            failures.UnionWith(noKills);
            return (lowest, failures);
        }

        var noKillSet = new HashSet<(int Member, int Encounter)>(noKills);
        for (var r = 0; r < reportCodes.Count; r++)
        {
            var players = playersByReport[reportCodes[r]];
            var alias = $"r{r}";
            if (!reportData.TryGetPath(out var report, alias))
            {
                if (HasFieldError(fightsDoc.RootElement, "reportData", alias))
                {
                    foreach (var e in wanted)
                    {
                        MarkReportFailure(players, e);
                    }
                }

                continue;
            }

            var actorIds = new Dictionary<int, List<int>>();
            var hasActors = report.TryGetPath(out var actors, "actors", "actors") && actors.ValueKind == JsonValueKind.Array;
            var actorError = HasFieldError(fightsDoc.RootElement, "reportData", alias, "actors");
            if (hasActors)
            {
                foreach (var actor in actors.EnumerateArray())
                {
                    if (actor.GetNumberOrNull("id") is not { } id
                        || actor.GetStringOrNull("name") is not { Length: > 0 } name
                        || actor.GetStringOrNull("server") is not { Length: > 0 } server)
                    {
                        continue;
                    }

                    foreach (var i in players)
                    {
                        if (string.Equals(name, members[i].Name, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(server, members[i].World.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase))
                        {
                            if (!actorIds.TryGetValue((int)id, out var matchingPlayers))
                            {
                                actorIds[(int)id] = matchingPlayers = [];
                            }

                            matchingPlayers.Add(i);
                        }
                    }
                }
            }

            foreach (var e in wanted)
            {
                var field = $"f{e}";
                if (HasFieldError(fightsDoc.RootElement, "reportData", alias, field))
                {
                    MarkReportFailure(players, e);
                }

                if (!report.TryGetPath(out var fights, field) || fights.ValueKind != JsonValueKind.Array || fights.GetArrayLength() == 0)
                {
                    continue;
                }

                if (actorError || !hasActors)
                {
                    MarkReportFailure(players, e);
                }

                foreach (var fight in fights.EnumerateArray())
                {
                    if (fight.GetNumberOrNull("fightPercentage") is not { } percent
                        || !fight.TryGetPath(out var friendly, "friendlyPlayers")
                        || friendly.ValueKind != JsonValueKind.Array)
                    {
                        MarkReportFailure(players, e);
                        continue;
                    }

                    foreach (var friend in friendly.EnumerateArray())
                    {
                        if (friend.ValueKind != JsonValueKind.Number || !friend.TryGetInt32(out var actorId)
                            || !actorIds.TryGetValue(actorId, out var matchingPlayers))
                        {
                            continue;
                        }

                        foreach (var i in matchingPlayers)
                        {
                            if (noKillSet.Contains((i, e)) && (!lowest.TryGetValue((i, e), out var current) || percent < current))
                            {
                                lowest[(i, e)] = percent;
                            }
                        }
                    }
                }
            }
        }

        return (lowest, failures);

        void MarkReportFailure(List<int> players, int encounter)
        {
            foreach (var i in players)
            {
                if (noKillSet.Contains((i, encounter)))
                {
                    failures.Add((i, encounter));
                }
            }
        }
    }
}

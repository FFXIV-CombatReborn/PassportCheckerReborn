using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace PassportCheckerReborn.Integrations.Tomestone;

public sealed class TomestoneService : IDisposable
{
    private const string ApiBaseUrl = "https://tomestone.gg/api";
    private const int MaxConcurrentRequests = 4;

    private readonly ApiHttpClient http = new(MaxConcurrentRequests);
    private readonly ExpiringCache<(string World, string Name, string Duty), TomestoneCharacterInfo> results = new(TimeSpan.FromMinutes(5));
    private readonly ConcurrentDictionary<(string World, string Name, string Duty), Lazy<Task<TomestoneCharacterInfo>>> inFlight = new();

    public TomestoneService()
    {
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public void Dispose()
    {
        http.Dispose();
    }

    public async Task<TomestoneCharacterInfo?> GetCharacterInfoAsync(string playerName, string world, string? dutyName = null)
    {
        if (string.IsNullOrWhiteSpace(playerName) || string.IsNullOrWhiteSpace(world))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(dutyName))
        {
            return new TomestoneCharacterInfo();
        }

        var key = (world, playerName, dutyName);
        if (results.TryGet(key, out var cached))
        {
            return cached;
        }

        var lookup = inFlight.GetOrAdd(key, static (key, service) => new Lazy<Task<TomestoneCharacterInfo>>(() =>
            service.results.TryGet(key, out var cached)
                ? Task.FromResult(cached)
                : service.LookUpAsync(key.Name, key.World, key.Duty)), this);
        try
        {
            return await lookup.Value;
        }
        finally
        {
            inFlight.TryRemove(KeyValuePair.Create(key, lookup));
        }
    }

    private async Task<TomestoneCharacterInfo> LookUpAsync(string playerName, string world, string dutyName)
    {
        var (encounter, fallback) = TomestoneEncounters.Find(dutyName);

        var info = new TomestoneCharacterInfo();
        var server = Uri.EscapeDataString(world);
        var name = Uri.EscapeDataString(playerName);

        var emptyProfile = false;
        var outcome = await FetchAsync($"{ApiBaseUrl}/character/profile/{server}/{name}", root =>
        {
            emptyProfile = root.ValueKind == JsonValueKind.Array && root.GetArrayLength() == 0;
            if (emptyProfile)
            {
                return;
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("Unrecognized Tomestone character profile.");
            }

            TomestoneParser.ParseProfileEncounters(info, root, dutyName, encounter);
            if (fallback != null && !HasEncounterData(info))
            {
                TomestoneParser.ParseProfileEncounters(info, root, dutyName, fallback);
            }
        });

        info.NotFound = outcome == FetchOutcome.NotFound;
        info.ActivityHidden = outcome == FetchOutcome.Hidden;
        var complete = outcome != FetchOutcome.Failed;
        if (outcome == FetchOutcome.Answered && !emptyProfile)
        {
            foreach (var part in new[] { encounter, fallback })
            {
                if (part != null && !info.ActivityHidden && !HasEncounterData(info))
                {
                    complete &= await FetchEncounterEndpointsAsync(info, server, name, part);
                }
            }
        }

        info.LookupFailed = !complete;
        if (complete)
        {
            results.Set((world, playerName, dutyName), info);
        }

        return info;
    }

    private static bool HasEncounterData(TomestoneCharacterInfo info)
    {
        return info.ProgPoint != null || info.TotalClears.HasValue || info.BestPercent.HasValue;
    }

    private async Task<bool> FetchEncounterEndpointsAsync(TomestoneCharacterInfo info, string server, string name, TomestoneEncounterParams encounter)
    {
        var query = $"{server}/{name}"
            + $"?expansion={Uri.EscapeDataString(encounter.Expansion)}"
            + $"&zone={Uri.EscapeDataString(encounter.Zone)}"
            + $"&encounter={Uri.EscapeDataString(encounter.Encounter)}";

        var longest = 0.0;
        string? previousGraphPage = null;
        string? previousActivityPage = null;
        var graph = FetchPagesAsync($"{ApiBaseUrl}/character/progression-graph/{query}", "graphPage",
            (root, _) => TomestoneParser.ParseGraphPage(root, info, ref longest, ref previousGraphPage), forbiddenMeansHidden: true);
        var activity = FetchPagesAsync($"{ApiBaseUrl}/character/activity/{query}", "page",
            (root, page) => TomestoneParser.ParseActivityPage(root, info, page, ref previousActivityPage));
        var outcomes = await Task.WhenAll(graph, activity);
        info.ActivityHidden = Array.Exists(outcomes, outcome => outcome == FetchOutcome.Hidden);
        return Array.TrueForAll(outcomes, outcome => outcome is FetchOutcome.Answered or FetchOutcome.Hidden);
    }

    private async Task<FetchOutcome> FetchPagesAsync(string url, string pageParameter, Func<JsonElement, int, bool> parsePage,
        bool forbiddenMeansHidden = false)
    {
        for (var page = 1; ; page++)
        {
            var hasNextPage = false;
            var outcome = await FetchAsync($"{url}&{pageParameter}={page}",
                root => hasNextPage = parsePage(root, page), forbiddenMeansHidden);
            if (outcome != FetchOutcome.Answered || !hasNextPage)
            {
                return outcome;
            }
        }
    }

    private async Task<FetchOutcome> FetchAsync(string url, Action<JsonElement> parse, bool forbiddenMeansHidden = false)
    {
        try
        {
            using var response = await http.SendAsync(() => CreateRequest(url));
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return FetchOutcome.NotFound;
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                if (forbiddenMeansHidden)
                {
                    return FetchOutcome.Hidden;
                }

                using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
                if (error.RootElement.GetStringOrNull("error")?.Contains("hidden", StringComparison.OrdinalIgnoreCase) == true)
                {
                    return FetchOutcome.Hidden;
                }
            }

            if (!response.IsSuccessStatusCode)
            {
                Plugin.Log.Debug($"[TomestoneService] {(int)response.StatusCode} from {url}");
                return FetchOutcome.Failed;
            }

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            parse(doc.RootElement);
            return FetchOutcome.Answered;
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug(ex, $"[TomestoneService] Request failed: {url}");
            return FetchOutcome.Failed;
        }
    }

    private static HttpRequestMessage CreateRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        var apiKey = Plugin.Configuration.Tomestone.ApiKey;
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        return request;
    }

    private enum FetchOutcome
    {
        Failed,
        NotFound,
        Hidden,
        Answered,
    }
}

using PassportCheckerReborn.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PassportCheckerReborn.Players;

public sealed class CidCache : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromDays(1);

    private readonly ConfigSiblingFile file;
    private readonly Dictionary<ulong, CidCacheEntry> entries = [];
    private bool dirty;

    public CidCache()
    {
        file = new ConfigSiblingFile(Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "cid_cache.json"), 1, "saved player names", Serialize);
        Load();
    }

    public int Count => entries.Count;

    public bool TryGet(ulong contentId, out CidCacheEntry? entry)
    {
        return entries.TryGetValue(contentId, out entry);
    }

    public void Set(ulong contentId, string name, ushort worldId, string worldName)
    {
        if (contentId == 0 || string.IsNullOrEmpty(name))
        {
            return;
        }

        entries[contentId] = new CidCacheEntry(name, worldId, worldName, DateTime.UtcNow);
        dirty = true;
    }

    public bool NeedsRefresh(ulong contentId)
    {
        var cutoff = DateTime.UtcNow - RefreshInterval;
        return entries.TryGetValue(contentId, out var entry) && entry.LastSeen < cutoff && entry.LastRefreshed < cutoff;
    }

    public void MarkRefreshed(ulong contentId)
    {
        if (entries.TryGetValue(contentId, out var entry))
        {
            entries[contentId] = entry with { LastRefreshed = DateTime.UtcNow };
            dirty = true;
        }
    }

    public void Save()
    {
        if (dirty)
        {
            dirty = false;
            file.MarkChanged();
        }
    }

    public void Update(long now)
    {
        file.Update(now);
    }

    public void Dispose()
    {
        Save();
        file.Flush();
    }

    private string Serialize()
    {
        return JsonSerializer.Serialize(entries);
    }

    private void Load()
    {
        if (file.Load<Dictionary<string, CidCacheEntry>>() is not { } saved)
        {
            return;
        }

        foreach (var (key, entry) in saved)
        {
            if (ulong.TryParse(key, out var contentId) && contentId != 0 && !string.IsNullOrEmpty(entry?.Name))
            {
                entries[contentId] = entry;
            }
        }
    }
}

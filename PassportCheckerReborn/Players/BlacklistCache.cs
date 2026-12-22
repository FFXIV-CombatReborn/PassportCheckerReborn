using PassportCheckerReborn.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PassportCheckerReborn.Players;

public sealed class BlacklistCache : IDisposable
{
    private readonly ConfigSiblingFile file;
    private readonly Dictionary<string, BlacklistCacheEntry> entries = new(StringComparer.OrdinalIgnoreCase);

    public BlacklistCache()
    {
        file = new ConfigSiblingFile(Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "blacklist_cache.json"), 1, "saved blacklist", Serialize);
        Load();
    }

    public int Count => entries.Count;

    public bool Contains(string key)
    {
        return entries.ContainsKey(key);
    }

    public void ReplaceAll(IReadOnlyCollection<string> keys)
    {
        if (IsSameSet(keys))
        {
            return;
        }

        entries.Clear();
        foreach (var key in keys)
        {
            var atIndex = key.IndexOf('@');
            var name = atIndex >= 0 ? key[..atIndex] : key;
            var world = atIndex >= 0 ? key[(atIndex + 1)..] : string.Empty;
            entries[key] = new BlacklistCacheEntry(name, world, DateTime.UtcNow);
        }

        file.MarkChanged();
    }

    public void Clear()
    {
        ReplaceAll([]);
    }

    public void Update(long now)
    {
        file.Update(now);
    }

    public void Dispose()
    {
        file.Flush();
    }

    private bool IsSameSet(IReadOnlyCollection<string> keys)
    {
        if (keys.Count != entries.Count)
        {
            return false;
        }

        foreach (var key in keys)
        {
            if (!entries.ContainsKey(key))
            {
                return false;
            }
        }

        return true;
    }

    private string Serialize()
    {
        return JsonSerializer.Serialize(entries);
    }

    private void Load()
    {
        if (file.Load<Dictionary<string, BlacklistCacheEntry>>() is not { } saved)
        {
            return;
        }

        foreach (var (key, entry) in saved)
        {
            if (entry != null)
            {
                entries[key] = entry;
            }
        }
    }
}

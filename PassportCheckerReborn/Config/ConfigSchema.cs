using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace PassportCheckerReborn.Config;

public sealed class ConfigNodeInfo
{
    private readonly List<ConfigSetting> settings = [];

    internal ConfigNodeInfo(ConfigNodeAttribute attribute)
    {
        Key = attribute.Key;
        Version = attribute.Version;
        Retired = new HashSet<string>(attribute.Retired, StringComparer.Ordinal);
        Migrations = ConfigMigrations.For(Key);
        if (Migrations.Count != Version - 1)
        {
            throw new InvalidOperationException($"Config node {Key} is version {Version} but has {Migrations.Count} migration steps.");
        }
    }

    public string Key { get; }
    public int Version { get; }
    public IReadOnlySet<string> Retired { get; }
    public IReadOnlyList<Func<JObject, JObject>> Migrations { get; }
    public IReadOnlyList<ConfigSetting> Settings => settings;

    public ConfigSetting? Find(string key, StringComparison comparison = StringComparison.Ordinal)
    {
        foreach (var setting in settings)
        {
            if (setting.Key.Equals(key, comparison))
            {
                return setting;
            }
        }

        foreach (var setting in settings)
        {
            foreach (var former in setting.FormerKeys)
            {
                if (former.Equals(key, comparison))
                {
                    return setting;
                }
            }
        }

        return null;
    }

    internal void Add(ConfigSetting setting)
    {
        foreach (var key in (string[])[setting.Key, .. setting.FormerKeys])
        {
            if (Retired.Contains(key) || Find(key) != null)
            {
                throw new InvalidOperationException($"The key {Key}.{key} of {setting.Path} is retired or used twice.");
            }
        }

        settings.Add(setting);
        settings.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
    }
}

public static class ConfigSchema
{
    private static readonly List<ConfigNodeInfo> NodeList = Build();

    public static IReadOnlyList<ConfigNodeInfo> Nodes => NodeList;

    public static IEnumerable<ConfigSetting> AllSettings
    {
        get
        {
            foreach (var node in NodeList)
            {
                foreach (var setting in node.Settings)
                {
                    yield return setting;
                }
            }
        }
    }

    public static ConfigNodeInfo? FindNode(string key, StringComparison comparison = StringComparison.Ordinal)
    {
        foreach (var node in NodeList)
        {
            if (node.Key.Equals(key, comparison))
            {
                return node;
            }
        }

        return null;
    }

    public static ConfigSetting? FindPath(string? path)
    {
        var dot = path?.LastIndexOf('.') ?? -1;
        return dot > 0
            ? FindNode(path![..dot], StringComparison.OrdinalIgnoreCase)?.Find(path[(dot + 1)..], StringComparison.OrdinalIgnoreCase)
            : null;
    }

    public static ConfigSetting<T> Get<T>(string node, string key)
    {
        return FindNode(node)?.Find(key) as ConfigSetting<T>
            ?? throw new ArgumentException($"{node}.{key} is not a {typeof(T).Name} setting.");
    }

    private static List<ConfigNodeInfo> Build()
    {
        var nodes = new List<ConfigNodeInfo>();
        var defaults = new Configuration();
        foreach (var owner in typeof(Configuration).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attribute = owner.PropertyType.GetCustomAttribute<ConfigNodeAttribute>()
                ?? throw new InvalidOperationException($"{owner.Name} is not a config node.");
            var node = new ConfigNodeInfo(attribute);
            foreach (var property in owner.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property is { CanRead: true, SetMethod.IsPublic: true })
                {
                    var setting = ConfigSetting.Create(node, owner, property);
                    setting.DefaultToken = ConfigJson.ToToken(setting.GetBoxed(defaults));
                    node.Add(setting);
                }
            }

            foreach (var setting in node.Settings)
            {
                if (setting.DependsOnKey is { } key)
                {
                    setting.DependsOn = node.Find(key) as ConfigSetting<bool>
                        ?? throw new InvalidOperationException($"{setting.Path} depends on {node.Key}.{key}, which is not a switch in the same node.");
                }
            }

            nodes.Add(node);
        }

        nodes.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        return nodes;
    }
}

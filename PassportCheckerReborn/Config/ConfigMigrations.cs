using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace PassportCheckerReborn.Config;

public static class ConfigMigrations
{
    private static readonly Dictionary<string, Func<JObject, JObject>[]> Steps = new(StringComparer.Ordinal);

    public static IReadOnlyList<Func<JObject, JObject>> For(string node)
    {
        return Steps.GetValueOrDefault(node) ?? [];
    }
}

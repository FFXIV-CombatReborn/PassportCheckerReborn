using System;

namespace PassportCheckerReborn.Config;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ConfigNodeAttribute(string key) : Attribute
{
    public string Key { get; } = key;
    public int Version { get; init; } = 1;
    public string[] Retired { get; init; } = [];
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class SettingAttribute(string label, string description) : Attribute
{
    public string Label { get; } = label;
    public string Description { get; } = description;
    public string? Keywords { get; init; }
    public bool Secret { get; init; }
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class SettingRangeAttribute(double min, double max, double step) : Attribute
{
    public double Min { get; } = min;
    public double Max { get; } = max;
    public double Step { get; } = step;
    public string Format { get; init; } = "%.0f";
    public float DisplayFactor { get; init; } = 1f;
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class DependsOnAttribute(string setting) : Attribute
{
    public string Setting { get; } = setting;
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class FormerKeysAttribute(params string[] keys) : Attribute
{
    public string[] Keys { get; } = keys;
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class LegacyKeyAttribute(string key) : Attribute
{
    public string Key { get; } = key;
}

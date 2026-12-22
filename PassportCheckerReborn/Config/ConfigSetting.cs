using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace PassportCheckerReborn.Config;

public abstract class ConfigSetting
{
    private string? defaultText;
    private string? rowLabel;
    private string? resetId;
    private string? overrideId;
    private string? resetTooltip;
    private string? disabledDescription;
    private (string Owner, string Tooltip, string Description)? overrideText;

    private protected ConfigSetting(ConfigNodeInfo node, PropertyInfo property)
    {
        Node = node;
        Key = property.Name;
        Path = $"{node.Key}.{Key}";
        ValueType = property.PropertyType;
        Display = property.GetCustomAttribute<SettingAttribute>();
        Range = property.GetCustomAttribute<SettingRangeAttribute>();
        DependsOnKey = property.GetCustomAttribute<DependsOnAttribute>()?.Setting;
        FormerKeys = property.GetCustomAttribute<FormerKeysAttribute>()?.Keys ?? [];
        LegacyKey = property.GetCustomAttribute<LegacyKeyAttribute>()?.Key ?? Key;
    }

    public ConfigNodeInfo Node { get; }
    public string Key { get; }
    public string Path { get; }
    public Type ValueType { get; }
    public SettingAttribute? Display { get; }
    public SettingRangeAttribute? Range { get; }
    public string? DependsOnKey { get; }
    public ConfigSetting<bool>? DependsOn { get; internal set; }
    public IReadOnlyList<string> FormerKeys { get; }
    public string LegacyKey { get; }
    public JToken DefaultToken { get; internal set; } = JValue.CreateNull();

    public bool IsSecret => Display?.Secret == true;
    public string Label => Display?.Label ?? Key;
    public string Description => Display?.Description ?? string.Empty;
    public string SearchText => $"{Label} {Description} {Display?.Keywords}";

    public string DefaultText => defaultText ??= ConfigJson.Format(CreateDefault()) is { Length: > 0 } text ? text : "empty";
    public string RowLabel => rowLabel ??= $"{Label}###{Path}";
    public string ResetId => resetId ??= $"##reset_{Path}";
    public string OverrideId => overrideId ??= $"##override_{Path}";
    public string ResetTooltip => resetTooltip ??= $"You set this value. Click to reset it to the default ({DefaultText}).";

    public string DisabledDescription => disabledDescription ??= DependsOn == null
        ? Description
        : $"{Description} Turn on \"{DependsOn.Label}\" to change this.";

    public abstract object? GetBoxed(Configuration root);

    public abstract void SetBoxed(Configuration root, object? value);

    public object? CreateDefault()
    {
        return ConfigJson.ToValue(DefaultToken, ValueType);
    }

    public (string Tooltip, string Description) OverrideText(string owner)
    {
        if (overrideText is not { } cached || cached.Owner != owner)
        {
            var tooltip = $"Set by {owner}. Changing it here keeps your value.";
            cached = (owner, tooltip, $"{tooltip} {Description}");
            overrideText = cached;
        }

        return (cached.Tooltip, cached.Description);
    }

    public override string ToString()
    {
        return Path;
    }

    internal static ConfigSetting Create(ConfigNodeInfo node, PropertyInfo owner, PropertyInfo property)
    {
        var type = typeof(ConfigSetting<>).MakeGenericType(property.PropertyType);
        return (ConfigSetting)Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance, null, [node, owner, property], null)!;
    }
}

public sealed class ConfigSetting<T> : ConfigSetting
{
    private readonly Func<Configuration, T> getter;
    private readonly Action<Configuration, T> setter;

    private ConfigSetting(ConfigNodeInfo node, PropertyInfo owner, PropertyInfo property) : base(node, property)
    {
        var bind = typeof(ConfigSetting<T>).GetMethod(nameof(Bind), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(owner.PropertyType);
        (getter, setter) = ((Func<Configuration, T>, Action<Configuration, T>))bind.Invoke(null, [owner, property])!;
    }

    public T Get(Configuration root)
    {
        return getter(root);
    }

    public override object? GetBoxed(Configuration root)
    {
        return getter(root);
    }

    public override void SetBoxed(Configuration root, object? value)
    {
        setter(root, (T)value!);
    }

    private static (Func<Configuration, T>, Action<Configuration, T>) Bind<TOwner>(PropertyInfo owner, PropertyInfo property)
        where TOwner : class
    {
        var getOwner = owner.GetMethod!.CreateDelegate<Func<Configuration, TOwner>>();
        var get = property.GetMethod!.CreateDelegate<Func<TOwner, T>>();
        var set = property.SetMethod!.CreateDelegate<Action<TOwner, T>>();
        return (root => get(getOwner(root)), (root, value) => set(getOwner(root), value));
    }
}

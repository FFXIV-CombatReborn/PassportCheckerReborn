using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;

namespace PassportCheckerReborn.Config;

public sealed class ConfigStore
{
    public const string CommandOwner = "command";
    public static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(5);

    private const int FormatVersion = 1;
    private const long UiTimeout = 500;

    private readonly ConfigFileWriter writer;
    private readonly HashSet<ConfigSetting> stored = [];
    private readonly Dictionary<ConfigSetting, OverrideState> overrides = [];
    private readonly Dictionary<ConfigSetting, (JToken Before, object? Live)> drafts = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> unknownValues = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> nodeExtras = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> newerNodes = [];
    private readonly JObject unknownNodes = [];
    private readonly JObject rootExtras = [];
    private readonly Queue<ConfigSetting> pendingChanges = [];
    private JToken profiles = new JObject();
    private SaveTimer timer;
    private bool readOnly;
    private bool raising;
    private bool uiItemActive;
    private long uiReportedAt;

    private ConfigStore(string path)
    {
        writer = new ConfigFileWriter(path);
        foreach (var setting in ConfigSchema.AllSettings)
        {
            setting.SetBoxed(Config, setting.CreateDefault());
        }
    }

    public Configuration Config { get; } = new();

    public event Action<ConfigSetting>? Changed;

    public static ConfigStore Load(string path)
    {
        if (ConfigFiles.RecoverFromDowngrade(path, static text => ConfigJson.ParseObject(text).ContainsKey("Format")) is { } older)
        {
            ConfigProblems.Report($"An older version of the plugin replaced your settings. The ones this version saved last were restored, and the older file was kept as {Path.GetFileName(older)}.");
        }

        var candidates = ConfigFiles.LoadCandidates(path);
        foreach (var candidate in candidates)
        {
            try
            {
                var root = ConfigJson.ParseObject(File.ReadAllText(candidate));
                var store = new ConfigStore(path);
                if (root.ContainsKey("Format"))
                {
                    store.LoadStandard(root, candidate);
                }
                else
                {
                    store.Import(root, candidate);
                }

                if (candidate != path)
                {
                    ConfigProblems.Report($"Your settings were restored from {Path.GetFileName(candidate)}.");
                    store.MarkChanged();
                }

                return store;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, $"[Config] Could not read {Path.GetFileName(candidate)}.");
                if (candidate == path)
                {
                    ConfigProblems.Report($"The settings file could not be read and was kept as {ConfigFiles.Quarantine(candidate) ?? Path.GetFileName(candidate)}.");
                }
            }
        }

        if (candidates.Count > 0)
        {
            ConfigProblems.Report("No readable settings were found, so every setting is back to its default.");
        }

        var fresh = new ConfigStore(path);
        fresh.MarkChanged();
        return fresh;
    }

    public bool IsStored(ConfigSetting setting)
    {
        return stored.Contains(setting);
    }

    public string? OverrideOwner(ConfigSetting setting)
    {
        return overrides.TryGetValue(setting, out var state) ? state.Entries[^1].Owner : null;
    }

    public bool Set(ConfigSetting setting, object? value)
    {
        var validated = ConfigValidation.Validate(setting, value, out var valid);
        if (!valid)
        {
            return false;
        }

        Store(setting, validated, true);
        return true;
    }

    public void Reset(ConfigSetting setting)
    {
        Store(setting, setting.CreateDefault(), false);
    }

    public void Draft(ConfigSetting setting, object? value)
    {
        var validated = ConfigValidation.Validate(setting, value, out var valid);
        if (!valid)
        {
            return;
        }

        var before = drafts.TryGetValue(setting, out var draft) ? draft.Before : Token(setting);
        drafts[setting] = (before, validated);
        setting.SetBoxed(Config, validated);
    }

    public bool SetTemporary(string owner, ConfigSetting setting, object? value)
    {
        var validated = ConfigValidation.Validate(setting, value, out var valid);
        if (!valid || string.IsNullOrWhiteSpace(owner))
        {
            return false;
        }

        CommitDraft(setting);
        var before = Token(setting);
        if (!overrides.TryGetValue(setting, out var state))
        {
            state = new OverrideState(before);
            overrides[setting] = state;
        }

        state.Remove(owner);
        state.Entries.Add((owner, ConfigJson.ToToken(validated)));
        Apply(setting, validated, before);
        return true;
    }

    public int ClearTemporary(string owner)
    {
        if (overrides.Count == 0)
        {
            return 0;
        }

        var cleared = 0;
        foreach (var setting in ConfigSchema.AllSettings)
        {
            if (!overrides.TryGetValue(setting, out var state) || !state.Contains(owner))
            {
                continue;
            }

            CommitDraft(setting);
            cleared++;
            if (!overrides.ContainsKey(setting))
            {
                continue;
            }

            state.Remove(owner);
            var before = Token(setting);
            var next = state.UserToken;
            if (state.Entries.Count > 0)
            {
                next = state.Entries[^1].Value;
            }
            else
            {
                overrides.Remove(setting);
            }

            Apply(setting, ConfigJson.ToValue(next, setting.ValueType), before);
        }

        return cleared;
    }

    public void ReportUi(bool itemActive)
    {
        uiItemActive = itemActive;
        uiReportedAt = Environment.TickCount64;
    }

    public void Update()
    {
        if (drafts.Count == 0 && !timer.Pending)
        {
            return;
        }

        var now = Environment.TickCount64;
        if (!uiItemActive || now - uiReportedAt > UiTimeout)
        {
            CommitDrafts();
        }

        Write(now, false);
    }

    public void Flush()
    {
        CommitDrafts();
        Write(0, true);
        writer.WaitIdle(FlushTimeout);
    }

    private void MarkChanged()
    {
        timer.Mark(Environment.TickCount64);
    }

    private void Write(long now, bool force)
    {
        if (timer.TryTake(now, force) && !readOnly)
        {
            writer.Enqueue(Snapshot());
        }
    }

    private void Store(ConfigSetting setting, object? value, bool isUserValue)
    {
        var before = drafts.Remove(setting, out var draft) ? draft.Before : Token(setting);
        overrides.Remove(setting);
        if (isUserValue)
        {
            stored.Add(setting);
        }
        else
        {
            stored.Remove(setting);
        }

        MarkChanged();
        Apply(setting, value, before);
    }

    private void Apply(ConfigSetting setting, object? value, JToken before)
    {
        setting.SetBoxed(Config, value);
        if (!JToken.DeepEquals(before, Token(setting)))
        {
            Raise(setting);
        }
    }

    private void CommitDrafts()
    {
        if (drafts.Count == 0)
        {
            return;
        }

        foreach (var setting in (ConfigSetting[])[.. drafts.Keys])
        {
            CommitDraft(setting);
        }
    }

    private void CommitDraft(ConfigSetting setting)
    {
        if (drafts.TryGetValue(setting, out var draft))
        {
            Store(setting, draft.Live, true);
        }
    }

    private void Raise(ConfigSetting setting)
    {
        pendingChanges.Enqueue(setting);
        if (raising)
        {
            return;
        }

        raising = true;
        while (pendingChanges.TryDequeue(out var next))
        {
            foreach (var handler in Delegate.EnumerateInvocationList(Changed))
            {
                try
                {
                    handler(next);
                }
                catch (Exception ex)
                {
                    Plugin.Log.Error(ex, $"[Config] Reacting to a change of {next.Path} failed.");
                }
            }
        }

        raising = false;
    }

    private JToken Token(ConfigSetting setting)
    {
        return ConfigJson.ToToken(setting.GetBoxed(Config));
    }

    private JToken UserToken(ConfigSetting setting)
    {
        return overrides.TryGetValue(setting, out var state) ? state.UserToken
            : drafts.TryGetValue(setting, out var draft) ? draft.Before
            : Token(setting);
    }

    private void Import(JObject legacy, string source)
    {
        if (!ConfigFiles.KeepPreStandardCopy(source))
        {
            readOnly = true;
            ConfigProblems.Report("Your old settings could not be backed up, so changes won't be saved this session.");
        }

        if (legacy.Value<int?>("Version") is not >= 2
            && legacy["UiAccentColor"] is { } accent
            && ConfigJson.ToValue(accent, typeof(System.Numerics.Vector4)) is System.Numerics.Vector4 color
            && ColorJsonConverter.Format(color) == ColorJsonConverter.Format(M3.DefaultSeed))
        {
            legacy.Remove("UiAccentColor");
        }

        foreach (var setting in ConfigSchema.AllSettings)
        {
            if (legacy[setting.LegacyKey] is { } value)
            {
                (value as JObject)?.Remove("$type");
                LoadValue(setting, value);
                if (JToken.DeepEquals(Token(setting), setting.DefaultToken))
                {
                    stored.Remove(setting);
                }
            }
        }

        MarkChanged();
        Plugin.Log.Information("[Config] Imported the settings from before the new format.");
    }

    private void LoadStandard(JObject root, string source)
    {
        if (root["Format"] is not { Type: JTokenType.Integer } format)
        {
            throw new InvalidDataException("The settings file has no usable format.");
        }

        if (format.Value<long>() > FormatVersion)
        {
            readOnly = true;
            ConfigProblems.Report("Your settings come from a newer version of the plugin, so changes won't be saved this session.");
        }

        if (root["Nodes"] is not JObject nodes)
        {
            if (readOnly)
            {
                return;
            }

            throw new InvalidDataException("The settings file has no usable nodes.");
        }

        foreach (var property in root.Properties())
        {
            if (property.Name == "Profiles")
            {
                profiles = property.Value.DeepClone();
            }
            else if (property.Name is not ("Format" or "Nodes"))
            {
                rootExtras[property.Name] = property.Value.DeepClone();
            }
        }

        string? kept = null;
        foreach (var property in nodes.Properties())
        {
            if (ConfigSchema.FindNode(property.Name) is not { } node)
            {
                unknownNodes[property.Name] = property.Value.DeepClone();
                continue;
            }

            try
            {
                LoadNode(node, property.Value);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, $"[Config] Could not load the {node.Key} settings.");
                ResetNode(node);
                kept ??= ConfigFiles.Quarantine(source, true);
                ConfigProblems.Report($"The {node.Key} settings could not be read and are back to their defaults. The file was kept as {kept ?? Path.GetFileName(source)}.");
            }
        }
    }

    private void LoadNode(ConfigNodeInfo node, JToken token)
    {
        if (token is not JObject source
            || source["Version"] is not { Type: JTokenType.Integer } storedVersion
            || source["Values"] is not JObject storedValues)
        {
            throw new InvalidDataException("The node has no usable version or values.");
        }

        var version = storedVersion.Value<int>();
        var values = (JObject)storedValues.DeepClone();
        if (version > node.Version)
        {
            newerNodes[node] = (JObject)source.DeepClone();
            ConfigProblems.Report($"The {node.Key} settings come from a newer version of the plugin and won't be saved this session.");
        }

        for (var step = Math.Max(version, 1); step < node.Version; step++)
        {
            values = node.Migrations[step - 1](values);
        }

        var extras = new JObject();
        foreach (var property in source.Properties())
        {
            if (property.Name is not ("Version" or "Values"))
            {
                extras[property.Name] = property.Value.DeepClone();
            }
        }

        nodeExtras[node] = extras;

        var unknown = new JObject();
        foreach (var property in values.Properties())
        {
            if (node.Find(property.Name) == null && !node.Retired.Contains(property.Name))
            {
                unknown[property.Name] = property.Value.DeepClone();
            }
        }

        unknownValues[node] = unknown;

        foreach (var setting in node.Settings)
        {
            var value = values[setting.Key];
            for (var i = 0; value == null && i < setting.FormerKeys.Count; i++)
            {
                value = values[setting.FormerKeys[i]];
            }

            if (value != null)
            {
                LoadValue(setting, value);
            }
        }
    }

    private void LoadValue(ConfigSetting setting, JToken value)
    {
        try
        {
            var validated = ConfigValidation.Validate(setting, ConfigJson.ToValue(value, setting.ValueType), out var valid);
            if (valid)
            {
                setting.SetBoxed(Config, validated);
                stored.Add(setting);
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug($"[Config] {setting.Path}: {ex.GetType().Name}");
        }

        Plugin.Log.Warning($"[Config] {setting.Path} has an invalid value and uses its default.");
    }

    private void ResetNode(ConfigNodeInfo node)
    {
        foreach (var setting in node.Settings)
        {
            setting.SetBoxed(Config, setting.CreateDefault());
            stored.Remove(setting);
        }

        unknownValues.Remove(node);
        nodeExtras.Remove(node);
        newerNodes.Remove(node);
    }

    private string Snapshot()
    {
        var nodes = (JObject)unknownNodes.DeepClone();
        foreach (var node in ConfigSchema.Nodes)
        {
            if (newerNodes.TryGetValue(node, out var newer))
            {
                nodes[node.Key] = newer.DeepClone();
                continue;
            }

            var values = unknownValues.TryGetValue(node, out var unknown) ? (JObject)unknown.DeepClone() : [];
            foreach (var setting in node.Settings)
            {
                if (stored.Contains(setting))
                {
                    values[setting.Key] = UserToken(setting);
                }
            }

            var content = new JObject
            {
                ["Version"] = node.Version,
                ["Values"] = ConfigJson.Sorted(values),
            };
            CopyExtras(nodeExtras.GetValueOrDefault(node), content);
            nodes[node.Key] = content;
        }

        var root = new JObject
        {
            ["Format"] = FormatVersion,
            ["Nodes"] = ConfigJson.Sorted(nodes),
            ["Profiles"] = profiles.DeepClone(),
        };
        CopyExtras(rootExtras, root);
        return ConfigJson.Write(root, true);
    }

    private static void CopyExtras(JObject? extras, JObject target)
    {
        if (extras == null)
        {
            return;
        }

        foreach (var property in ConfigJson.Sorted(extras).Properties())
        {
            target[property.Name] = property.Value.DeepClone();
        }
    }

    private sealed class OverrideState(JToken userToken)
    {
        public JToken UserToken { get; } = userToken;
        public List<(string Owner, JToken Value)> Entries { get; } = [];

        public bool Contains(string owner)
        {
            return Entries.Exists(entry => entry.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase));
        }

        public void Remove(string owner)
        {
            Entries.RemoveAll(entry => entry.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase));
        }
    }
}

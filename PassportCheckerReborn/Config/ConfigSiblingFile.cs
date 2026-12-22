using System;
using System.IO;
using System.Text.Json;

namespace PassportCheckerReborn.Config;

public sealed class ConfigSiblingFile
{
    private readonly int version;
    private readonly string contents;
    private readonly Func<string> serialize;
    private readonly ConfigFileWriter writer;
    private SaveTimer timer;
    private bool readOnly;

    public ConfigSiblingFile(string path, int version, string contents, Func<string> serialize)
    {
        this.version = version;
        this.contents = contents;
        this.serialize = serialize;
        writer = new ConfigFileWriter(path);
    }

    public T? Load<T>() where T : class
    {
        var path = writer.Path;
        if (ConfigFiles.RecoverFromDowngrade(path, IsStandard) is { } older)
        {
            ConfigProblems.Report($"An older version of the plugin replaced the {contents}. They were restored, and the older file was kept as {Path.GetFileName(older)}.");
        }

        foreach (var candidate in ConfigFiles.LoadCandidates(path))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(candidate));
                var storedVersion = ReadVersion(document.RootElement);
                var data = storedVersion > 0 ? document.RootElement.GetProperty("Data") : document.RootElement;
                var result = data.Deserialize<T>() ?? throw new JsonException("The file holds no data.");
                if (storedVersion == 0)
                {
                    readOnly = !ConfigFiles.KeepPreStandardCopy(candidate);
                    MarkChanged();
                }
                else if (storedVersion > version)
                {
                    readOnly = true;
                    ConfigProblems.Report($"The {contents} come from a newer version of the plugin and won't be saved this session.");
                }

                if (candidate != path)
                {
                    ConfigProblems.Report($"The {contents} were restored from {Path.GetFileName(candidate)}.");
                    MarkChanged();
                }

                return result;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, $"[Config] Could not load the {contents} from {Path.GetFileName(candidate)}.");
                if (candidate == path)
                {
                    ConfigProblems.Report($"The {contents} could not be read. The file was kept as {ConfigFiles.Quarantine(candidate) ?? Path.GetFileName(candidate)}.");
                }
            }
        }

        return null;
    }

    public void MarkChanged()
    {
        timer.Mark(Environment.TickCount64);
    }

    public void Update(long now)
    {
        if (timer.Pending)
        {
            Write(now, false);
        }
    }

    public void Flush()
    {
        Write(0, true);
        writer.WaitIdle(ConfigStore.FlushTimeout);
    }

    private void Write(long now, bool force)
    {
        if (timer.TryTake(now, force) && !readOnly)
        {
            writer.Enqueue($"{{\"Version\":{version},\"Data\":{serialize()}}}");
        }
    }

    private static bool IsStandard(string text)
    {
        using var document = JsonDocument.Parse(text);
        return ReadVersion(document.RootElement) > 0;
    }

    private static int ReadVersion(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object && root.GetPropertyCount() == 2 && root.TryGetProperty("Data", out _)
            && root.TryGetProperty("Version", out var stored) && stored.ValueKind == JsonValueKind.Number && stored.TryGetInt32(out var number)
                ? number
                : 0;
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PassportCheckerReborn.Config;

public sealed class ConfigFileWriter(string path)
{
    private const int MaxAttempts = 4;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly Lock gate = new();
    private string? pending;
    private Task task = Task.CompletedTask;
    private bool running;

    public string Path { get; } = path;

    public void Enqueue(string text)
    {
        lock (gate)
        {
            pending = text;
            if (!running)
            {
                running = true;
                task = Task.Run(WriteLoop);
            }
        }
    }

    public void WaitIdle(TimeSpan timeout)
    {
        Task current;
        lock (gate)
        {
            current = task;
        }

        if (!current.Wait(timeout))
        {
            Plugin.Log.Error($"[Config] {System.IO.Path.GetFileName(Path)} was not written in time.");
        }
    }

    private void WriteLoop()
    {
        var attempts = 0;
        string? text = null;
        while (true)
        {
            lock (gate)
            {
                if (pending != null)
                {
                    text = pending;
                    pending = null;
                    attempts = 0;
                }

                if (text == null)
                {
                    running = false;
                    return;
                }
            }

            try
            {
                ConfigFiles.WriteAtomic(Path, text);
                text = null;
            }
            catch (Exception ex)
            {
                attempts++;
                if (attempts < MaxAttempts)
                {
                    Thread.Sleep(RetryDelay);
                    continue;
                }

                text = null;
                Plugin.Log.Error(ex, "[Config] A settings file could not be written.");
                ConfigProblems.Report($"{System.IO.Path.GetFileName(Path)} could not be saved. See /xllog for details.");
            }
        }
    }
}

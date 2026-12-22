using System.Collections.Generic;
using System.Threading;

namespace PassportCheckerReborn.Config;

public static class ConfigProblems
{
    private static readonly List<string> Problems = [];
    private static int count;

    public static void Report(string problem)
    {
        Plugin.Log.Warning($"[Config] {problem}");
        lock (Problems)
        {
            Problems.Add(problem);
            Volatile.Write(ref count, Problems.Count);
        }
    }

    public static string? Take()
    {
        if (Volatile.Read(ref count) == 0)
        {
            return null;
        }

        lock (Problems)
        {
            var text = string.Join("\n", Problems);
            Problems.Clear();
            Volatile.Write(ref count, 0);
            return text;
        }
    }
}

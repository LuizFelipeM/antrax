using System.Text.RegularExpressions;

namespace Antrax.Cli;

internal static class TextScan
{
    public static bool Contains(string path, string marker)
    {
        return File.Exists(path) && File.ReadAllText(path).Contains(marker, StringComparison.Ordinal);
    }

    public static bool ContainsExactLine(string path, string line)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        foreach (var current in File.ReadLines(path))
        {
            if (string.Equals(current, line, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool Matches(string path, string pattern)
    {
        return File.Exists(path) && Regex.IsMatch(File.ReadAllText(path), pattern);
    }

    public static int CountContains(string path, string marker)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        var count = 0;
        foreach (var line in File.ReadLines(path))
        {
            if (line.Contains(marker, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    public static int CountExact(string path, string line)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        var count = 0;
        foreach (var current in File.ReadLines(path))
        {
            if (string.Equals(current, line, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    public static string? FirstValue(string path, string prefix)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                return line[prefix.Length..];
            }
        }

        return null;
    }

    public static void Dump(string path)
    {
        if (File.Exists(path))
        {
            Console.Error.Write(File.ReadAllText(path));
        }
    }
}

namespace Antrax.Cli;

internal sealed class LogFile
{
    public LogFile(string directory, string fileName)
    {
        Directory.CreateDirectory(directory);
        DirectoryPath = directory;
        Path = System.IO.Path.Combine(directory, fileName);
    }

    public string DirectoryPath { get; }

    public string Path { get; }

    public void WriteHeader(string title)
    {
        File.WriteAllText(Path, title + Environment.NewLine + "started_utc=" + UtcNow() + Environment.NewLine);
    }

    public void Append(string text)
    {
        File.AppendAllText(Path, text);
        if (!text.EndsWith(Environment.NewLine, StringComparison.Ordinal))
        {
            File.AppendAllText(Path, Environment.NewLine);
        }
    }

    public void Tee(string text)
    {
        Console.WriteLine(text);
        Append(text);
    }

    public void TeeError(string text)
    {
        Console.Error.WriteLine(text);
        Append(text);
    }

    public static string UtcNow() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
}

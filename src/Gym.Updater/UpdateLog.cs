using System.Globalization;

namespace Gym.Updater;

/// <summary>A small text log next to the updater's files; one older file is kept.</summary>
internal sealed class UpdateLog(string file)
{
    private const long MaxBytes = 1024 * 1024;
    private readonly Lock writing = new();

    public void Write(string message)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}");
        Console.WriteLine(line);
        lock (writing)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (new FileInfo(file) is { Exists: true, Length: > MaxBytes })
                {
                    File.Move(file, file + ".old", overwrite: true);
                }

                File.AppendAllText(file, line + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The log never stops an update.
            }
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Gym.Updates;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(ProductInfo))]
[JsonSerializable(typeof(UpdateManifest))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
[JsonSerializable(typeof(CheckState))]
[JsonSerializable(typeof(DownloadSwitch))]
[JsonSerializable(typeof(UpdateJob))]
[JsonSerializable(typeof(UpdateResult))]
[JsonSerializable(typeof(StationStatus))]
[JsonSerializable(typeof(AppAnswer))]
[JsonSerializable(typeof(StationAddress))]
[JsonSerializable(typeof(DatabaseAdmin))]
[JsonSerializable(typeof(HealthAnswer))]
internal sealed partial class UpdateJson : JsonSerializerContext;

/// <summary>Small JSON files that survive a power cut: written next to the target, flushed to the disk, then swapped in.</summary>
internal static class JsonFile
{
    private const int MaxBytes = 256 * 1024;

    public static T? Read<T>(string path, JsonTypeInfo<T> type)
        where T : class
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return stream.Length > MaxBytes ? null : JsonSerializer.Deserialize(stream, type);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, type);
            stream.Flush(flushToDisk: true);
        }

        // A reader can hold the old file for a moment (the apps poll the status).
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && (ex is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(100);
            }
        }
    }
}

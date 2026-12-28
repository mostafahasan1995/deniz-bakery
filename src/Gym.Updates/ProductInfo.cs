using System.Text.Json;

namespace Gym.Updates;

/// <summary>Which of the two setups: the server PC's or the station PCs'.</summary>
public enum SetupRole
{
    Server,
    Station,
}

/// <summary>
/// Everything the updater knows about the product (installer/product.json, installed as Setup\product.json): the one
/// place to change for another product built from this code. Only administrators can write the installed file.
/// </summary>
public sealed record ProductInfo
{
    public const string FileName = "product.json";

    /// <summary>In every signed manifest: a setup of another product is refused, also when the same key signed it.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>The folder in Program Files.</summary>
    public required string AppFolder { get; init; }

    /// <summary>The folder in %ProgramData%.</summary>
    public required string DataFolder { get; init; }

    public required ServerProduct Server { get; init; }

    public required StationProduct Station { get; init; }

    /// <summary>Where the server looks for a new release, in this order; the settings can replace the list.</summary>
    public IReadOnlyList<string> UpdateAddresses { get; init; } = [];

    /// <summary>
    /// The public halves of the owner's signing keys (base64 of the SubjectPublicKeyInfo, ECDSA P-256). More than one
    /// while a key is being replaced. Empty: updates are off.
    /// </summary>
    public IReadOnlyList<string> PublicKeys { get; init; } = [];

    public SetupProduct Setup(SetupRole role) => role == SetupRole.Server ? Server : Station;

    public string TaskName(SetupRole role) => $"{Name} Update ({role})";

    public string ProgramData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), DataFolder);

    public static ProductInfo Load(string file)
    {
        var product = JsonSerializer.Deserialize(File.ReadAllBytes(file), UpdateJson.Default.ProductInfo)
            ?? throw new InvalidDataException($"{file} is empty.");
        return product;
    }

    /// <summary>The installed product file under the program folder; null when this is not an installed copy.</summary>
    public static ProductInfo? TryLoadInstalled(string appFolder)
    {
        var file = Path.Combine(appFolder, "Setup", FileName);
        return File.Exists(file) ? Load(file) : null;
    }
}

public record SetupProduct
{
    /// <summary>Inno Setup's AppId, with its braces: the uninstall key that holds the installed version.</summary>
    public required string AppId { get; init; }

    /// <summary>The setup's file name without "-x.y.z.exe".</summary>
    public required string SetupName { get; init; }

    public required string Service { get; init; }

    /// <summary>The apps this setup installs, relative to the program folder: closed by the setup, reopened after it.</summary>
    public IReadOnlyList<string> Apps { get; init; } = [];

    public string FileNameFor(ReleaseVersion version) => $"{SetupName}-{version}.exe";
}

public sealed record ServerProduct : SetupProduct
{
    public required string DatabaseService { get; init; }

    public required string Database { get; init; }

    public required string DatabaseOwner { get; init; }

    public required string HealthUrl { get; init; }
}

public sealed record StationProduct : SetupProduct;

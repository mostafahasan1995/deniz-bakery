using System.Security.Cryptography;
using System.Text.Json;

namespace Gym.Updates;

/// <summary>One setup in the manifest.</summary>
public sealed record ManifestFile
{
    public required SetupRole Role { get; init; }

    public required string Name { get; init; }

    public required long Size { get; init; }

    /// <summary>Lower-case hex.</summary>
    public required string Sha256 { get; init; }
}

/// <summary>update.json of a release, signed by the owner (update.json.sig).</summary>
public sealed record UpdateManifest
{
    public const string FileName = "update.json";
    public const string SignatureFileName = "update.json.sig";
    public const int CurrentFormat = 1;
    public const int MaxBytes = 64 * 1024;
    public const long MaxSetupBytes = 2L * 1024 * 1024 * 1024;

    public required int Format { get; init; }

    public required string Product { get; init; }

    public required string Version { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    public required IReadOnlyList<ManifestFile> Files { get; init; }
}

/// <summary>A manifest whose signature, product and content were checked. The only way to get one is <see cref="Verify"/>.</summary>
public sealed class VerifiedManifest
{
    private VerifiedManifest(ReleaseVersion version, IReadOnlyList<ManifestFile> files, byte[] content, string signature)
    {
        Version = version;
        Files = files;
        Content = content;
        Signature = signature;
    }

    public ReleaseVersion Version { get; }

    public IReadOnlyList<ManifestFile> Files { get; }

    /// <summary>The exact bytes that were signed.</summary>
    public byte[] Content { get; }

    public string Signature { get; }

    public ManifestFile File(SetupRole role) => Files.First(file => file.Role == role);

    /// <summary>
    /// Checks the signature first, over the exact bytes, and only then reads the content: the product, a plain version,
    /// one setup per role with the name this product gives it, a sensible size and a SHA-256.
    /// </summary>
    public static VerifiedManifest Verify(byte[] content, string signature, ProductInfo product)
    {
        if (product.PublicKeys.Count == 0)
        {
            throw new UpdateException(UpdateErrors.NoKey, "This version has no update key: updates are off.");
        }

        if (content.Length > UpdateManifest.MaxBytes || !IsSigned(content, signature, product.PublicKeys))
        {
            throw new UpdateException(UpdateErrors.BadSignature, "The update list is not signed with the owner's key.");
        }

        UpdateManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(content, UpdateJson.Default.UpdateManifest);
        }
        catch (JsonException ex)
        {
            throw new UpdateException(UpdateErrors.BadManifest, "The update list cannot be read.", ex);
        }

        if (manifest is null || manifest.Format != UpdateManifest.CurrentFormat || !ReleaseVersion.TryParse(manifest.Version, out var version))
        {
            throw new UpdateException(UpdateErrors.BadManifest, "The update list has an unknown format.");
        }

        if (!string.Equals(manifest.Product, product.Id, StringComparison.Ordinal))
        {
            throw new UpdateException(UpdateErrors.OtherProduct, $"The update is for another product ({manifest.Product}).");
        }

        foreach (var role in Enum.GetValues<SetupRole>())
        {
            var files = manifest.Files.Where(file => file.Role == role).ToList();
            if (files.Count != 1
                || files[0].Name != product.Setup(role).FileNameFor(version)
                || files[0].Size is <= 0 or > UpdateManifest.MaxSetupBytes
                || files[0].Sha256.Length != 64
                || !files[0].Sha256.All(char.IsAsciiHexDigitLower))
            {
                throw new UpdateException(UpdateErrors.BadManifest, $"The update list has no valid {role} setup.");
            }
        }

        return new VerifiedManifest(version, manifest.Files, content, signature);
    }

    private static bool IsSigned(byte[] content, string signature, IReadOnlyList<string> publicKeys)
    {
        byte[] signatureBytes;
        try
        {
            signatureBytes = Convert.FromBase64String(signature.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        foreach (var key in publicKeys)
        {
            try
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
                if (ecdsa.KeySize == 256
                    && ecdsa.VerifyData(content, signatureBytes, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                // Not this key (or not a signature at all): try the next one.
            }
        }

        return false;
    }
}

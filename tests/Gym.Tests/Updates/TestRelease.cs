using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>A made-up product with a throwaway key, and signed releases of it.</summary>
internal sealed class TestRelease : IDisposable
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public TestRelease() => Product = NewProduct(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));

    public ProductInfo Product { get; }

    public static ProductInfo NewProduct(params string[] publicKeys) => new()
    {
        Id = "testgym",
        Name = "TestGym",
        AppFolder = "TestGym",
        DataFolder = "TestGym",
        Server = new ServerProduct
        {
            AppId = "{A}", SetupName = "Test-Server-Setup", Service = "TestServer", Apps = ["Admin\\Test.Admin.exe"],
            DatabaseService = "TestDatabase", Database = "test", DatabaseOwner = "test", HealthUrl = "http://localhost:1/health",
        },
        Station = new StationProduct { AppId = "{B}", SetupName = "Test-Station-Setup", Service = "TestUpdater", Apps = ["Reception\\Test.Reception.exe"] },
        UpdateAddresses = ["https://updates.example.com/"],
        PublicKeys = publicKeys,
    };

    public static byte[] SetupBytes(string version, SetupRole role, int size = 200_000)
    {
        var bytes = new byte[size];
        new Random(HashCode.Combine(version.Length, version[^1], role)).NextBytes(bytes);
        return bytes;
    }

    /// <summary>update.json for these setups; the options make a wrong one.</summary>
    public static byte[] Manifest(string version, byte[] server, byte[] station, string product = "testgym", int format = 1, string? serverName = null) =>
        Encoding.UTF8.GetBytes($$"""
            {
              "format": {{format}}, "product": "{{product}}", "version": "{{version}}", "publishedAt": "2026-12-28T10:00:00+00:00",
              "files": [
                { "role": "server", "name": "{{serverName ?? $"Test-Server-Setup-{version}.exe"}}", "size": {{server.Length}}, "sha256": "{{Convert.ToHexStringLower(SHA256.HashData(server))}}" },
                { "role": "station", "name": "Test-Station-Setup-{{version}}.exe", "size": {{station.Length}}, "sha256": "{{Convert.ToHexStringLower(SHA256.HashData(station))}}" }
              ]
            }
            """);

    public string Sign(byte[] content) => Convert.ToBase64String(key.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

    /// <summary>The files of a good release, by name.</summary>
    public Dictionary<string, byte[]> Files(string version)
    {
        var server = SetupBytes(version, SetupRole.Server);
        var station = SetupBytes(version, SetupRole.Station);
        var manifest = Manifest(version, server, station);
        return new Dictionary<string, byte[]>
        {
            ["update.json"] = manifest,
            ["update.json.sig"] = Encoding.ASCII.GetBytes(Sign(manifest) + "\n"),
            [$"Test-Server-Setup-{version}.exe"] = server,
            [$"Test-Station-Setup-{version}.exe"] = station,
        };
    }

    public void Dispose() => key.Dispose();

    /// <summary>A temporary program folder; on Windows only administrators may write in it, like in Program Files.</summary>
    public static string NewAppFolder(bool adminOnly = true)
    {
        var folder = Directory.CreateTempSubdirectory("gym-update-").FullName;
        if (OperatingSystem.IsWindows())
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var sids = new List<string> { "S-1-5-18", "S-1-5-32-544" };
            if (!adminOnly)
            {
                sids.Add("S-1-5-32-545");
            }

            foreach (var sid in sids)
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(sid), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
            }

            new DirectoryInfo(folder).SetAccessControl(security);
        }

        return folder;
    }
}

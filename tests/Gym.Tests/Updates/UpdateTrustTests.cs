using System.Text;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>What the installed programs accept as an update: only the owner's signature, for this product, exactly.</summary>
public sealed class UpdateTrustTests : IDisposable
{
    private static readonly byte[] Server = TestRelease.SetupBytes("1.2.3", SetupRole.Server, 100);
    private static readonly byte[] Station = TestRelease.SetupBytes("1.2.3", SetupRole.Station, 100);
    private readonly TestRelease release = new();

    public void Dispose() => release.Dispose();

    private static string CodeOf(Action action) => Assert.Throws<UpdateException>(action).Code;

    [Fact]
    public void A_signed_list_of_this_product_is_accepted()
    {
        var content = TestRelease.Manifest("1.2.3", Server, Station);
        var manifest = VerifiedManifest.Verify(content, release.Sign(content) + "\r\n", release.Product);
        Assert.Equal(new ReleaseVersion(1, 2, 3), manifest.Version);
        Assert.Equal("Test-Station-Setup-1.2.3.exe", manifest.File(SetupRole.Station).Name);
        Assert.Equal(100, manifest.File(SetupRole.Server).Size);
    }

    [Fact]
    public void Another_key_no_signature_or_one_changed_byte_is_refused()
    {
        using var other = new TestRelease();
        var content = TestRelease.Manifest("1.2.3", Server, Station);
        var changed = (byte[])content.Clone();
        changed[^3] = (byte)' ';
        Assert.Equal(UpdateErrors.BadSignature, CodeOf(() => VerifiedManifest.Verify(content, other.Sign(content), release.Product)));
        Assert.Equal(UpdateErrors.BadSignature, CodeOf(() => VerifiedManifest.Verify(content, "", release.Product)));
        Assert.Equal(UpdateErrors.BadSignature, CodeOf(() => VerifiedManifest.Verify(content, "not base64!", release.Product)));
        Assert.Equal(UpdateErrors.BadSignature, CodeOf(() => VerifiedManifest.Verify(changed, release.Sign(content), release.Product)));
    }

    [Fact]
    public void Without_a_public_key_nothing_is_accepted()
    {
        var content = TestRelease.Manifest("1.2.3", Server, Station);
        Assert.Equal(UpdateErrors.NoKey, CodeOf(() => VerifiedManifest.Verify(content, release.Sign(content), TestRelease.NewProduct())));
    }

    [Fact]
    public void While_a_key_is_replaced_both_keys_count()
    {
        using var next = new TestRelease();
        var both = release.Product with { PublicKeys = [.. release.Product.PublicKeys, .. next.Product.PublicKeys] };
        var content = TestRelease.Manifest("1.2.3", Server, Station);
        Assert.NotNull(VerifiedManifest.Verify(content, release.Sign(content), both));
        Assert.NotNull(VerifiedManifest.Verify(content, next.Sign(content), both));
    }

    [Fact]
    public void Another_product_with_the_same_key_is_refused()
    {
        var content = TestRelease.Manifest("1.2.3", Server, Station, product: "testbakery");
        Assert.Equal(UpdateErrors.OtherProduct, CodeOf(() => VerifiedManifest.Verify(content, release.Sign(content), release.Product)));
    }

    [Theory]
    [InlineData("1.2", 1, null)]
    [InlineData("1.2.3-rc1", 1, null)]
    [InlineData("1.2.3", 2, null)]
    [InlineData("1.2.3", 1, "..\\\\..\\\\evil.exe")]
    [InlineData("1.2.3", 1, "Test-Server-Setup-1.2.4.exe")]
    public void A_signed_list_with_a_strange_content_is_refused(string version, int format, string? serverName)
    {
        var content = TestRelease.Manifest(version, Server, Station, format: format, serverName: serverName);
        Assert.Equal(UpdateErrors.BadManifest, CodeOf(() => VerifiedManifest.Verify(content, release.Sign(content), release.Product)));
    }

    [Fact]
    public void Signed_text_that_is_no_list_is_refused()
    {
        var content = Encoding.UTF8.GetBytes("hello");
        Assert.Equal(UpdateErrors.BadManifest, CodeOf(() => VerifiedManifest.Verify(content, release.Sign(content), release.Product)));
    }

    [Theory]
    [InlineData("0.9.0", "0.10.0")]
    [InlineData("0.9.9", "1.0.0")]
    [InlineData("1.0.1", "1.0.2")]
    public void Versions_compare_by_number(string lower, string higher)
    {
        Assert.True(ReleaseVersion.Parse(lower) < ReleaseVersion.Parse(higher));
        Assert.False(ReleaseVersion.Parse(lower) >= ReleaseVersion.Parse(higher));
    }

    [Fact]
    public void The_version_of_a_program_may_carry_a_suffix()
    {
        Assert.True(ReleaseVersion.TryParseProgram("0.8.0+c430c31", out var version));
        Assert.Equal("0.8.0", version.ToString());
        Assert.False(ReleaseVersion.TryParse("0.8.0+c430c31", out _));
        Assert.False(ReleaseVersion.TryParse("0.8", out _));
        Assert.False(ReleaseVersion.TryParse("-1.8.0", out _));
    }

    [Fact]
    public void A_folder_others_can_write_in_is_refused()
    {
        var safe = TestRelease.NewAppFolder();
        var open = TestRelease.NewAppFolder(adminOnly: false);
        try
        {
            var folders = new UpdateFolders(safe, SetupRole.Server);
            folders.Create();
            folders.RequireAdminOnly();
            var other = new UpdateFolders(open, SetupRole.Server);
            other.Create();
            Assert.Equal(UpdateErrors.UnsafeFolder, CodeOf(other.RequireAdminOnly));
        }
        finally
        {
            Directory.Delete(safe, recursive: true);
            Directory.Delete(open, recursive: true);
        }
    }

    /// <summary>The one place that names this product; the setups are checked against it by build-installers.ps1.</summary>
    [Fact]
    public void The_product_file_of_this_repository_is_complete()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "installer", "product.json")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new FileNotFoundException("installer/product.json");
        }

        var product = ProductInfo.Load(Path.Combine(folder, "installer", "product.json"));
        Assert.Equal("titanfit", product.Id);
        Assert.All(product.UpdateAddresses, address => Assert.True(UpdateSettings.TryNormalizeAddress(address, out _)));
        Assert.All(product.PublicKeys, key =>
        {
            using var ecdsa = System.Security.Cryptography.ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
            Assert.Equal(256, ecdsa.KeySize);
        });
        Assert.Equal("TitanFit-Server-Setup-0.9.0.exe", product.Server.FileNameFor(new ReleaseVersion(0, 9, 0)));
        Assert.Equal("TitanFit Update (Station)", product.TaskName(SetupRole.Station));
    }
}

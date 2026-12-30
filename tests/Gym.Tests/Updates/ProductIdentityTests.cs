using System.Text.RegularExpressions;
using Gym.Contracts;
using Gym.UI.Station;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>
/// Deniz is a copy of TitanFit. Both may be on one network or one PC, so nothing that names the installed product may be
/// the same: setup ids, services, folders, database, ports, discovery words, the update list.
/// </summary>
public sealed class ProductIdentityTests
{
    // TitanFit's own values (its installer/product.json and src, v0.8.0).
    private static readonly string[] TitanFitAppIds = ["{F9725C28-3C15-4C8C-99BA-B5D5F7DE8F2C}", "{5891D355-E549-4044-8A8D-82BD75ADCEEA}"];

    private static string Repository
    {
        get
        {
            var folder = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(folder, "installer", "product.json")))
            {
                folder = Path.GetDirectoryName(folder) ?? throw new FileNotFoundException("installer/product.json");
            }

            return folder;
        }
    }

    [Fact]
    public void The_product_file_shares_nothing_with_TitanFit()
    {
        var product = ProductInfo.Load(Path.Combine(Repository, "installer", "product.json"));
        Assert.Equal(("deniz", "Deniz", "Deniz", "Deniz"), (product.Id, product.Name, product.AppFolder, product.DataFolder));
        Assert.Equal(("DenizServer", "DenizUpdater"), (product.Server.Service, product.Station.Service));
        string[] ids = [product.Server.AppId, product.Station.AppId];
        Assert.All(ids, id => Assert.Matches(@"^\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}$", id));
        Assert.Equal(2, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Empty(ids.Intersect(TitanFitAppIds, StringComparer.OrdinalIgnoreCase));
        Assert.All(product.UpdateAddresses, address => Assert.Contains("/deniz-bakery/", address, StringComparison.Ordinal));

        // A key of its own: a release signed for the gym is never taken here.
        const string titanFitKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdg88w/RWJb6U6L9saJqCsBRmPb+iflquNwS+xwOygQ0wIGt9QycG9JUJj0ae4rU1vuN++qWnuiTqSj8Oi/KhTQ==";
        Assert.NotEqual(titanFitKey, Assert.Single(product.PublicKeys));
    }

    [Fact]
    public void One_setup_brings_the_server_the_admin_app_and_the_cashier_and_none_brings_the_reception()
    {
        var product = ProductInfo.Load(Path.Combine(Repository, "installer", "product.json"));
        string[] apps = [@"Admin\Gym.Admin.exe", @"Cafeteria\Gym.Cafeteria.exe"];
        Assert.Equal(apps, product.Server.Apps);
        Assert.Equal(apps, product.Station.Apps.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Ports_and_the_discovery_word_are_its_own()
    {
        Assert.Equal((5091, "DENIZ-DISCOVER 1"), (DiscoveryProtocol.DefaultPort, DiscoveryProtocol.Request));
        Assert.False(DiscoveryProtocol.IsRequest("TITANFIT-DISCOVER 1"u8));
        Assert.Equal((5090, "http://localhost:5090"), (StationSettings.DefaultPort, StationSettings.DefaultServerUrl));
    }

    /// <summary>The scripts, the setups and the workflows name TitanFit nowhere (the solution's file name and one test aside).</summary>
    [Fact]
    public void No_script_or_workflow_still_points_to_TitanFit()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Repository, "installer"), "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Repository, ".github"), "*", SearchOption.AllDirectories));
        var left = files
            .SelectMany(file => File.ReadLines(file).Select(line => (File: Path.GetFileName(file), Line: line.Replace("TitanFit.slnx", "", StringComparison.Ordinal))))
            .Where(l => Regex.IsMatch(l.Line, @"titan ?fit", RegexOptions.IgnoreCase) && !l.Line.Contains("$other.id = 'titanfit'", StringComparison.Ordinal))
            .Select(l => l.File + ": " + l.Line.Trim())
            .ToList();
        Assert.Empty(left);
    }
}

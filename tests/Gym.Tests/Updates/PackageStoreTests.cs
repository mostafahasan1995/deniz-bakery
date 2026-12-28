using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>The download: cut lines go on or start again, and only a complete, checked release is ever offered.</summary>
public sealed class PackageStoreTests : IDisposable
{
    private static readonly Uri Address = new("http://updates.example.com/gym/");
    private static readonly ReleaseVersion Installed = new(1, 0, 0);
    private readonly TestRelease release = new();
    private readonly string app = TestRelease.NewAppFolder();
    private readonly FakeAddress web = new();
    private readonly List<string> log = [];
    private readonly UpdateFolders folders;
    private readonly PackageStore store;

    public PackageStoreTests()
    {
        folders = new UpdateFolders(app, SetupRole.Server);
        store = new PackageStore(new HttpClient(web), release.Product, folders, log.Add) { RetryDelay = TimeSpan.Zero };
    }

    public void Dispose()
    {
        release.Dispose();
        Directory.Delete(app, recursive: true);
    }

    private async Task<VerifiedManifest> DownloadBothAsync()
    {
        var manifest = await store.GetManifestAsync(Address, CancellationToken.None);
        await store.DownloadAsync(Address, manifest, SetupRole.Server, CancellationToken.None);
        await store.DownloadAsync(Address, manifest, SetupRole.Station, CancellationToken.None);
        return manifest;
    }

    private VerifiedManifest? Offered() => store.FindNewer(Installed, SetupRole.Server, SetupRole.Station);

    [Fact]
    public async Task A_new_release_is_offered_only_when_both_setups_are_there()
    {
        web.Files = release.Files("1.1.0");
        var manifest = await store.GetManifestAsync(Address, CancellationToken.None);
        Assert.Null(Offered());
        await store.DownloadAsync(Address, manifest, SetupRole.Server, CancellationToken.None);
        Assert.Null(Offered());
        await store.DownloadAsync(Address, manifest, SetupRole.Station, CancellationToken.None);
        Assert.Equal("1.1.0", Offered()?.Version.ToString());
        Assert.Equal(web.Files["Test-Server-Setup-1.1.0.exe"], await File.ReadAllBytesAsync(Path.Combine(folders.Packages, "1.1.0", "Test-Server-Setup-1.1.0.exe")));

        // Again: nothing is downloaded twice.
        web.Requests.Clear();
        await DownloadBothAsync();
        Assert.DoesNotContain(web.Requests, r => r.Contains(".exe", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("0.9.9")]
    public async Task The_same_or_an_older_release_is_never_offered(string version)
    {
        web.Files = release.Files(version);
        await DownloadBothAsync();
        Assert.Null(Offered());
    }

    [Fact]
    public async Task A_cut_download_goes_on_where_it_stopped()
    {
        web.Files = release.Files("1.1.0");
        web.CutAfter = 70_000;
        web.Cuts = 2;
        await DownloadBothAsync();
        Assert.NotNull(Offered());
        Assert.Contains("Test-Server-Setup-1.1.0.exe from 70000", web.Requests);
        Assert.Contains("Test-Server-Setup-1.1.0.exe from 140000", web.Requests);
    }

    [Fact]
    public async Task A_download_cut_for_good_goes_on_at_the_next_look()
    {
        web.Files = release.Files("1.1.0");
        web.CutAfter = 10_000;
        web.Cuts = 3;
        await Assert.ThrowsAnyAsync<IOException>(DownloadBothAsync);
        Assert.Null(Offered());
        web.Requests.Clear();
        await DownloadBothAsync();
        Assert.Contains("Test-Server-Setup-1.1.0.exe from 30000", web.Requests);
        Assert.NotNull(Offered());
    }

    [Fact]
    public async Task The_progress_goes_up_to_the_end_and_after_a_cut_from_where_it_was()
    {
        web.Files = release.Files("1.1.0");
        web.CutAfter = 10_000;
        web.Cuts = 3;
        var manifest = await store.GetManifestAsync(Address, CancellationToken.None);
        var size = manifest.File(SetupRole.Server).Size;
        Assert.Equal(0, store.Received(manifest, SetupRole.Server));

        var first = new List<long>();
        await Assert.ThrowsAnyAsync<IOException>(() => store.DownloadAsync(Address, manifest, SetupRole.Server, CancellationToken.None, first.Add));
        Assert.Equal((0L, 30_000L), (first[0], first[^1]));
        Assert.Equal(30_000, store.Received(manifest, SetupRole.Server));

        var second = new List<long>();
        await store.DownloadAsync(Address, manifest, SetupRole.Server, CancellationToken.None, second.Add);
        Assert.Equal((30_000L, size), (second[0], second[^1]));
        Assert.Equal(size, store.Received(manifest, SetupRole.Server));
        Assert.Equal(first.Concat(second).Order(), first.Concat(second));

        // Nothing to download: no progress, and so no notice.
        await store.DownloadAsync(Address, manifest, SetupRole.Server, CancellationToken.None, _ => Assert.Fail("It is here already."));
    }

    [Fact]
    public async Task An_address_that_cannot_go_on_sends_the_whole_file_again()
    {
        web.Files = release.Files("1.1.0");
        web.CutAfter = 70_000;
        web.Cuts = 1;
        web.IgnoresRanges = true;
        await DownloadBothAsync();
        Assert.NotNull(Offered());
    }

    [Fact]
    public async Task A_changed_file_is_refused_and_not_kept()
    {
        web.Files = release.Files("1.1.0");
        web.Files["Test-Server-Setup-1.1.0.exe"][5]++;
        var error = await Assert.ThrowsAsync<UpdateException>(DownloadBothAsync);
        Assert.Equal(UpdateErrors.BadFile, error.Code);
        Assert.Null(Offered());
        Assert.Empty(Directory.GetFiles(Path.Combine(folders.Packages, "1.1.0")));
    }

    [Fact]
    public async Task A_file_longer_than_the_list_says_is_refused()
    {
        web.Files = release.Files("1.1.0");
        web.Files["Test-Server-Setup-1.1.0.exe"] = [.. web.Files["Test-Server-Setup-1.1.0.exe"], 1, 2, 3];
        var error = await Assert.ThrowsAsync<UpdateException>(DownloadBothAsync);
        Assert.Equal(UpdateErrors.BadFile, error.Code);
    }

    [Fact]
    public async Task A_first_part_from_another_file_starts_again()
    {
        web.Files = release.Files("1.1.0");
        Directory.CreateDirectory(Path.Combine(folders.Packages, "1.1.0"));
        await File.WriteAllBytesAsync(Path.Combine(folders.Packages, "1.1.0", "Test-Server-Setup-1.1.0.exe.part"), new byte[5000]);
        await DownloadBothAsync();
        Assert.NotNull(Offered());
    }

    [Fact]
    public async Task A_list_changed_on_the_disk_is_not_offered()
    {
        web.Files = release.Files("1.1.0");
        await DownloadBothAsync();
        await File.AppendAllTextAsync(Path.Combine(folders.Packages, "1.1.0", "update.json"), " ");
        Assert.Null(Offered());
    }

    [Fact]
    public async Task An_address_without_a_list_is_a_connection_problem()
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(() => store.GetManifestAsync(Address, CancellationToken.None));
        Assert.True(PackageStore.IsConnectionProblem(error, CancellationToken.None));
    }

    [Theory]
    [InlineData("""{ "download": true }""", true)]
    [InlineData("""{"Download":true,"note":"agreed on Monday"}""", true)]
    [InlineData("\uFEFF{ \"download\": true }", true)]
    [InlineData("""{ "download": false }""", false)]
    [InlineData("""{ "download": "true" }""", null)]
    [InlineData("""{ "download": 1 }""", null)]
    [InlineData("""{ "download": null }""", null)]
    [InlineData("""{ "download": true""", null)]
    [InlineData("{}", null)]
    [InlineData("null", null)]
    [InlineData("true", null)]
    [InlineData("", null)]
    [InlineData("<html>Sign in to the network</html>", null)]
    [InlineData(null, false)]
    public async Task Only_a_clear_true_switches_the_download_on(string? content, bool? expected)
    {
        if (content is not null)
        {
            web.Files["switch.json"] = Encoding.UTF8.GetBytes(content);
        }

        if (expected is { } answer)
        {
            Assert.Equal(answer, await store.IsDownloadAllowedAsync(Address, CancellationToken.None));
        }
        else
        {
            var error = await Assert.ThrowsAsync<UpdateException>(() => store.IsDownloadAllowedAsync(Address, CancellationToken.None));
            Assert.Equal(UpdateErrors.BadSwitch, error.Code);
        }
    }

    [Fact]
    public async Task The_switch_is_never_an_old_copy_and_no_answer_is_a_connection_problem()
    {
        web.Files["switch.json"] = "{ \"download\": true }"u8.ToArray();
        await store.IsDownloadAllowedAsync(Address, CancellationToken.None);
        await Task.Delay(20);
        await store.IsDownloadAllowedAsync(Address, CancellationToken.None);
        Assert.Equal(2, web.Queries.Where(q => q.Length > 1).Distinct().Count());
        Assert.True(web.LastRequest?.CacheControl?.NoCache);

        web.Trouble = HttpStatusCode.ServiceUnavailable;
        var error = await Assert.ThrowsAnyAsync<HttpRequestException>(() => store.IsDownloadAllowedAsync(Address, CancellationToken.None));
        Assert.True(PackageStore.IsConnectionProblem(error, CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.RequestTimeout, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.BadGateway, false)]
    public async Task A_server_in_trouble_is_no_answer_of_the_switch(HttpStatusCode code, bool isAnswer)
    {
        web.Trouble = code;
        var error = await Assert.ThrowsAnyAsync<Exception>(() => store.IsDownloadAllowedAsync(Address, CancellationToken.None));
        Assert.Equal(isAnswer, error is UpdateException { Code: UpdateErrors.BadSwitch });
        Assert.Equal(!isAnswer, PackageStore.IsConnectionProblem(error, CancellationToken.None));
    }

    [Fact]
    public async Task No_message_names_the_address()
    {
        // Nobody listens there: the message of .NET has the address, ours does not.
        using var http = new HttpClient();
        var real = new PackageStore(http, release.Product, folders, log.Add) { RetryDelay = TimeSpan.Zero, Tries = 2 };
        var nobody = new Uri("http://127.0.0.1:1/gym/");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => real.IsDownloadAllowedAsync(nobody, CancellationToken.None));
        Assert.Contains("127.0.0.1", error.Message, StringComparison.Ordinal);
        List<string> messages = [PackageStore.Describe(error)];

        web.Files["switch.json"] = "{"u8.ToArray();
        messages.Add((await Assert.ThrowsAsync<UpdateException>(() => store.IsDownloadAllowedAsync(Address, CancellationToken.None))).Message);
        web.Files["update.json"] = new byte[UpdateManifest.MaxBytes + 1];
        messages.Add((await Assert.ThrowsAsync<UpdateException>(() => store.GetManifestAsync(Address, CancellationToken.None))).Message);

        web.Files = release.Files("1.1.0");
        var manifest = await store.GetManifestAsync(Address, CancellationToken.None);
        await Assert.ThrowsAsync<HttpRequestException>(() => real.DownloadAsync(nobody, manifest, SetupRole.Server, CancellationToken.None));
        await DownloadBothAsync();
        web.Files = release.Files("1.2.0");
        web.Files["Test-Server-Setup-1.2.0.exe"][5]++;
        messages.Add((await Assert.ThrowsAsync<UpdateException>(DownloadBothAsync)).Message);

        Assert.Contains(log, m => m.Contains("was cut", StringComparison.Ordinal));
        messages.AddRange(log);
        Assert.DoesNotContain(messages, m => m.Contains("127.0.0.1", StringComparison.Ordinal) || m.Contains("example.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Old_releases_are_deleted_but_not_the_one_the_stations_use()
    {
        foreach (var version in new[] { "0.9.0", "1.0.0", "1.1.0" })
        {
            web.Files = release.Files(version);
            await DownloadBothAsync();
        }

        store.DeleteOlderThan(new ReleaseVersion(1, 1, 0), keep: Installed);
        Assert.Equal(["1.0.0", "1.1.0"], Directory.GetDirectories(folders.Packages).Select(Path.GetFileName).Order());
    }

    private sealed class FakeAddress : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; set; } = [];

        public List<string> Requests { get; } = [];

        public int CutAfter { get; set; }

        public int Cuts { get; set; }

        public bool IgnoresRanges { get; set; }

        /// <summary>The web server answers everything with this.</summary>
        public HttpStatusCode? Trouble { get; set; }

        public List<string> Queries { get; } = [];

        public HttpRequestHeaders? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var name = Path.GetFileName(request.RequestUri!.AbsolutePath);
            var from = IgnoresRanges ? 0 : (int)(request.Headers.Range?.Ranges.First().From ?? 0);
            Requests.Add($"{name} from {from}");
            Queries.Add(request.RequestUri.Query);
            LastRequest = request.Headers;
            if (Trouble is { } trouble)
            {
                return Task.FromResult(new HttpResponseMessage(trouble));
            }

            if (!Files.TryGetValue(name, out var bytes))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            var rest = bytes.AsSpan(from).ToArray();
            HttpContent content = new ByteArrayContent(rest);
            if (Cuts > 0 && name.EndsWith(".exe", StringComparison.Ordinal))
            {
                Cuts--;
                content = new StreamContent(new CutStream(rest.AsSpan(0, Math.Min(CutAfter, rest.Length)).ToArray()));
            }

            var response = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = content };
            if (from > 0)
            {
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, bytes.Length - 1, bytes.Length);
            }

            return Task.FromResult(response);
        }
    }

    /// <summary>Gives its bytes, then the line is gone.</summary>
    private sealed class CutStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            return read > 0 ? read : throw new IOException("The line is gone.");
        }
    }
}

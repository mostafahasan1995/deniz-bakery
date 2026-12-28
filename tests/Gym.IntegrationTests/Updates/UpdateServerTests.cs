using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Gym.Api.Updates;
using Gym.Client;
using Gym.IntegrationTests.Api;
using Gym.IntegrationTests.Sync;
using Gym.Tests.Updates;
using Gym.Updates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gym.IntegrationTests.Api
{
    /// <summary>The Windows scheduled task, only remembered.</summary>
    internal sealed class RecordedUpdateTask : IUpdateTask
    {
        public string? Started { get; private set; }

        public bool Exists(string name) => Started is not null;

        public void CreateAndRun(string name, string exe, string arguments, string workFolder) => Started = $"{name}: {arguments}";
    }
}

namespace Gym.IntegrationTests.Updates
{
    /// <summary>
    /// The server's side of the one-press update on the real API: 1.0.0 is installed, a throwaway key, and two update
    /// addresses, each with its own switch: the gym's "own" server, without a release unless a test puts one there, and "gym"
    /// (like GitHub) with the release.
    /// </summary>
    public sealed class UpdateServerTests : IAsyncLifetime
    {
        private readonly TestRelease release = new();
        private readonly string app = TestRelease.NewAppFolder();
        private readonly UpdateFolders folders;
        private readonly ApiFactory fx;
        private WebApplication? web;
        private readonly ConcurrentQueue<string> requests = new();
        private Dictionary<string, byte[]> files = [];
        private Dictionary<string, byte[]> own = Switch("""{ "download": true }""");
        private string? secondSwitch = """{ "download": true }""";
        private bool ownIsDown;
        private bool secondIsDown;
        private int cuts;

        public UpdateServerTests()
        {
            folders = new UpdateFolders(app, SetupRole.Server);
            Directory.CreateDirectory(Path.Combine(app, "Setup"));
            Directory.CreateDirectory(Path.Combine(app, "Updater"));
            File.WriteAllText(folders.InstalledUpdater, "updater");
            JsonFile.Write(Path.Combine(app, "Setup", ProductInfo.FileName), release.Product, UpdateJson.Default.ProductInfo);
            fx = new ApiFactory { UpdateAppPath = app, UpdateVersion = "1.0.0" };
        }

        private string Host => web!.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

        private static Dictionary<string, byte[]> Switch(string content) => new() { ["switch.json"] = System.Text.Encoding.UTF8.GetBytes(content) };

        /// <summary>The files asked for since the last call, without the switch: what was downloaded, and from where.</summary>
        private string Downloads()
        {
            var seen = requests.Where(r => !r.EndsWith("switch.json", StringComparison.Ordinal)).ToList();
            requests.Clear();
            return string.Join(' ', seen);
        }

        public async Task InitializeAsync()
        {
            await fx.InitializeAsync();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            web = builder.Build();
            web.MapGet("/{address}/{name}", async (string address, string name, HttpContext context) =>
            {
                requests.Enqueue($"{address}/{name}" + (context.Request.Headers.Range.Count > 0 ? $"[{context.Request.Headers.Range}]" : ""));
                if (address == "own" ? ownIsDown : secondIsDown)
                {
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                }

                if (address != "own" && name == "switch.json")
                {
                    return secondSwitch is null ? Results.NotFound() : Results.Text(secondSwitch, "application/json");
                }

                if (!(address == "own" ? own : files).TryGetValue(name, out var bytes))
                {
                    return Results.NotFound();
                }

                if (cuts > 0 && name.EndsWith(".exe", StringComparison.Ordinal))
                {
                    // The line is gone after 60,000 bytes.
                    cuts--;
                    var from = (int)(context.Request.GetTypedHeaders().Range?.Ranges.First().From ?? 0);
                    context.Response.StatusCode = from > 0 ? StatusCodes.Status206PartialContent : StatusCodes.Status200OK;
                    context.Response.ContentLength = bytes.Length - from;
                    if (from > 0)
                    {
                        context.Response.Headers.ContentRange = $"bytes {from}-{bytes.Length - 1}/{bytes.Length}";
                    }

                    await context.Response.Body.WriteAsync(bytes.AsMemory(from, 60_000));
                    await context.Response.Body.FlushAsync();
                    await Task.Delay(300);
                    context.Abort();
                    return Results.Empty;
                }

                return Results.Bytes(bytes, "application/octet-stream", enableRangeProcessing: true);
            });
            await web.StartAsync();
        }

        public async Task DisposeAsync()
        {
            await web!.DisposeAsync();
            await ((IAsyncLifetime)fx).DisposeAsync();
            release.Dispose();
            Directory.Delete(app, recursive: true);
        }

        /// <summary>The settings file of the gym, changed by hand: the only place where the addresses can be set.</summary>
        private async Task WriteSettingsAsync(string json)
        {
            Directory.CreateDirectory(fx.DataPath);
            await File.WriteAllTextAsync(Path.Combine(fx.DataPath, UpdateSettings.FileName), json);
        }

        private async Task<GymApiClient> AdminWithAddressesAsync()
        {
            var admin = await fx.AdminAsync();
            await WriteSettingsAsync($$"""{ "time": "07:00", "addresses": ["{{Host}}/own/", "{{Host}}/gym/"] }""");
            return admin;
        }

        private async Task<GymLiveConnection> LiveAsync(GymApiClient client, Action<GymLiveConnection> listen)
        {
            var live = new GymLiveConnection(fx.Server.BaseAddress, () => Task.FromResult(client.AccessToken), options =>
            {
                options.HttpMessageHandlerFactory = _ => fx.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            });
            listen(live);
            await live.StartAsync();
            return live;
        }

        private static async Task<UpdateStatusDto> CheckAsync(GymApiClient client)
        {
            var status = await client.CheckForUpdateAsync();
            for (var i = 0; status.IsChecking && i < 300; i++)
            {
                await Task.Delay(100);
                status = await client.GetUpdateStatusAsync();
            }

            Assert.False(status.IsChecking);
            return status;
        }

        private static async Task<GymApiException> RefusedAsync(Func<Task> call) => await Assert.ThrowsAsync<GymApiException>(call);

        [Fact]
        public async Task The_release_from_the_second_address_then_the_button_and_one_press()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            var before = await admin.GetUpdateStatusAsync();
            Assert.Equal(("1.0.0", (string?)null, true, false), (before.CurrentVersion, before.AvailableVersion, before.IsOn, before.IsInstalling));
            Assert.Equal("update_changed", (await RefusedAsync(() => admin.StartUpdateAsync(new StartUpdateRequest("1.1.0")))).Code);

            var status = await CheckAsync(admin);
            Assert.Equal(("1.1.0", (string?)null, (string?)null), (status.AvailableVersion, status.CheckError, status.NotApprovedVersion));
            Assert.NotNull(status.LastGoodCheckAt);

            // Only for the version the button showed; every app hears it; then the SYSTEM task has it.
            Assert.Equal("update_changed", (await RefusedAsync(() => admin.StartUpdateAsync(new StartUpdateRequest("1.2.0")))).Code);
            var cashier = await fx.CashierAsync();
            var starting = new TaskCompletionSource<UpdateStartingEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var live = await LiveAsync(cashier, l => l.UpdateStarting += e => starting.TrySetResult(e));

            Assert.True((await cashier.StartUpdateAsync(new StartUpdateRequest("1.1.0"))).IsInstalling);
            Assert.Equal("1.1.0", (await starting.Task.WaitAsync(TimeSpan.FromSeconds(15))).Version);
            for (var i = 0; fx.UpdateTask.Started is null && i < 100; i++)
            {
                await Task.Delay(100);
            }

            Assert.Equal("TestGym Update (Server): run --role server", fx.UpdateTask.Started);
            var job = UpdateLauncher.ReadJob(folders)!;
            Assert.Equal(("1.0.0", "1.1.0", UpdatePhase.Prepared), (job.From, job.To, job.Phase));
            Assert.Equal("update_running", (await RefusedAsync(() => admin.StartUpdateAsync(new StartUpdateRequest("1.1.0")))).Code);
        }

        [Fact]
        public async Task What_is_not_the_owners_newer_release_never_shows_a_button()
        {
            ownIsDown = true;
            var admin = await AdminWithAddressesAsync();
            async Task ExpectAsync(string? error, Dictionary<string, byte[]> offered)
            {
                files = offered;
                var status = await CheckAsync(admin);
                Assert.Null(status.AvailableVersion);
                Assert.Equal(error, status.CheckError);
            }

            using var stranger = new TestRelease();
            await ExpectAsync(UpdateErrors.NoConnection, []);
            await ExpectAsync(UpdateErrors.BadSignature, stranger.Files("1.1.0"));

            var otherProduct = release.Files("1.1.0");
            otherProduct["update.json"] = TestRelease.Manifest("1.1.0", otherProduct["Test-Server-Setup-1.1.0.exe"], otherProduct["Test-Station-Setup-1.1.0.exe"], product: "bakery");
            otherProduct["update.json.sig"] = System.Text.Encoding.ASCII.GetBytes(release.Sign(otherProduct["update.json"]));
            await ExpectAsync(UpdateErrors.OtherProduct, otherProduct);

            var changed = release.Files("1.1.0");
            changed["Test-Station-Setup-1.1.0.exe"][1000]++;
            await ExpectAsync(UpdateErrors.BadFile, changed);

            await ExpectAsync(null, release.Files("0.9.0"));
            await ExpectAsync(null, release.Files("1.0.0"));

            // Nothing of it disturbed the gym's work.
            Assert.NotEmpty(await admin.GetPlansAsync());
        }

        [Fact]
        public async Task The_stations_get_only_their_setup_and_only_of_the_running_version()
        {
            var station = fx.CreateClient();
            Assert.Equal(HttpStatusCode.NotFound, (await station.GetAsync(new Uri("api/updates/station/update.json", UriKind.Relative))).StatusCode);

            var admin = await AdminWithAddressesAsync();
            files = release.Files("1.0.0");
            await CheckAsync(admin);
            Assert.Equal(files["update.json"], await station.GetByteArrayAsync(new Uri("api/updates/station/update.json", UriKind.Relative)));
            Assert.Equal(files["Test-Station-Setup-1.0.0.exe"], await station.GetByteArrayAsync(new Uri("api/updates/station/Test-Station-Setup-1.0.0.exe", UriKind.Relative)));

            using var rest = new HttpRequestMessage(HttpMethod.Get, "api/updates/station/Test-Station-Setup-1.0.0.exe");
            rest.Headers.Range = new RangeHeaderValue(150_000, null);
            var part = await station.SendAsync(rest);
            Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
            Assert.Equal(50_000, (await part.Content.ReadAsByteArrayAsync()).Length);

            foreach (var name in new[] { "Test-Server-Setup-1.0.0.exe", "..%2F..%2F..%2FSetup%2Fproduct.json", "Test-Station-Setup-1.1.0.exe" })
            {
                Assert.Equal(HttpStatusCode.NotFound, (await station.GetAsync(new Uri("api/updates/station/" + name, UriKind.Relative))).StatusCode);
            }

            // The next release waits: the stations still get the running one.
            files = release.Files("1.1.0");
            Assert.Equal("1.1.0", (await CheckAsync(admin)).AvailableVersion);
            Assert.Equal(HttpStatusCode.OK, (await station.GetAsync(new Uri("api/updates/station/Test-Station-Setup-1.0.0.exe", UriKind.Relative))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await station.GetAsync(new Uri("api/updates/station/Test-Station-Setup-1.1.0.exe", UriKind.Relative))).StatusCode);
        }

        [Fact]
        public async Task The_button_is_for_everybody_until_the_manager_takes_it_away()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            await CheckAsync(admin);
            var reception = await fx.ReceptionAsync();
            Assert.Equal("1.1.0", (await reception.GetUpdateStatusAsync()).AvailableVersion);
            Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(() => reception.GetUpdateSettingsAsync())).StatusCode);

            var position = (await admin.GetPositionPermissionsAsync()).Single(p => p.Code == PositionCodes.Receptionist);
            await admin.SetPositionPermissionsAsync(
                position.PositionId, new SetPositionPermissionsRequest([.. position.Permissions.Where(p => p != PermissionNames.SystemUpdate)]));
            Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(() => reception.GetUpdateStatusAsync())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(() => reception.StartUpdateAsync(new StartUpdateRequest("1.1.0")))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await RefusedAsync(() => fx.Anonymous().StartUpdateAsync(new StartUpdateRequest("1.1.0")))).StatusCode);
            Assert.Null(fx.UpdateTask.Started);
        }

        [Theory]
        [InlineData("""{ "download": false }""", null, "1.1.0")]
        [InlineData("""{ "download": "true" }""", UpdateErrors.BadSwitch, null)]
        [InlineData("not a switch", UpdateErrors.BadSwitch, null)]
        [InlineData(null, null, "1.1.0")]
        public async Task Without_a_clear_true_at_the_first_address_the_second_one_is_not_asked(string? content, string? error, string? notApproved)
        {
            files = release.Files("1.1.0");
            own = content is null ? [] : Switch(content);
            foreach (var name in new[] { "update.json", "update.json.sig" })
            {
                own[name] = files[name]; // the release is on both addresses; its signed list says which one it is
            }

            var admin = await AdminWithAddressesAsync();
            var status = await CheckAsync(admin); // the manager's "Check now" too
            Assert.Equal(((string?)null, error, notApproved), (status.AvailableVersion, status.CheckError, status.NotApprovedVersion));
            Assert.DoesNotContain(requests, r => r.StartsWith("gym/", StringComparison.Ordinal)); // its switch is on
            Assert.Equal(notApproved is null ? "" : "own/update.json own/update.json.sig", Downloads());
            Assert.False(Directory.Exists(folders.Packages) && Directory.EnumerateFileSystemEntries(folders.Packages).Any());
        }

        [Theory]
        [InlineData("""{ "download": true }""", "1.1.0", null, null)]
        [InlineData("""{ "download": false }""", null, null, "1.1.0")]
        [InlineData(null, null, null, "1.1.0")]
        [InlineData("{", null, UpdateErrors.BadSwitch, null)]
        public async Task When_the_first_address_cannot_be_reached_the_switch_of_the_second_one_decides(
            string? content, string? available, string? error, string? notApproved)
        {
            files = release.Files("1.1.0");
            secondSwitch = content;
            ownIsDown = true;
            var admin = await AdminWithAddressesAsync();
            var status = await CheckAsync(admin);
            Assert.Equal((available, error, notApproved), (status.AvailableVersion, status.CheckError, status.NotApprovedVersion));
            Assert.Equal(available is not null, Downloads().Contains(".exe", StringComparison.Ordinal));
        }

        [Fact]
        public async Task A_download_that_breaks_at_the_first_address_is_finished_at_the_second_and_the_apps_see_it()
        {
            files = release.Files("1.1.0");
            foreach (var (name, content) in files)
            {
                own[name] = content;
            }

            cuts = 3; // all tries at the first address: 180,000 of the 200,000 bytes of the first setup
            var admin = await AdminWithAddressesAsync();
            var cashier = await fx.CashierAsync();
            var events = new ConcurrentQueue<UpdateDownloadEvent>();
            var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var live = await LiveAsync(cashier, l => l.UpdateDownload += e =>
            {
                events.Enqueue(e);
                if (e.IsOver)
                {
                    over.TrySetResult();
                }
            });

            // An app that is opened in the middle sees the same.
            var started = DateTime.UtcNow;
            var status = await admin.CheckForUpdateAsync();
            for (var i = 0; status.Download is null && i < 100; i++)
            {
                await Task.Delay(50);
                status = await cashier.GetUpdateStatusAsync();
            }

            Assert.NotNull(status.Download);
            Assert.Equal(("1.1.0", 400_000L), (status.Download.Version, status.Download.Total));
            Assert.Equal((true, "1.1.0", (string?)null), (status.IsChecking, status.UnfinishedVersion, status.AvailableVersion));

            await over.Task.WaitAsync(TimeSpan.FromSeconds(60));
            var seconds = (DateTime.UtcNow - started).TotalSeconds;
            status = await cashier.GetUpdateStatusAsync();
            Assert.Equal(("1.1.0", (string?)null, (string?)null), (status.AvailableVersion, status.CheckError, status.UnfinishedVersion));
            Assert.Equal((false, (UpdateDownloadDto?)null), (status.IsChecking, status.Download));

            var seen = events.ToList();
            Assert.Equal(new UpdateDownloadEvent("1.1.0", 400_000, 400_000, true), seen[^1]);
            Assert.All(seen[..^1], e => Assert.Equal(("1.1.0", 400_000L, false), (e.Version, e.Total, e.IsOver)));
            Assert.Equal(seen.Select(e => e.Received).Order(), seen.Select(e => e.Received)); // it goes on, never back
            Assert.Contains(seen, e => e.Received is > 0 and < 400_000);
            Assert.InRange(seen.Count, 3, (int)seconds + 3); // at most one a second, and the last one

            var downloads = Downloads();
            Assert.Contains("own/Test-Server-Setup-1.1.0.exe", downloads, StringComparison.Ordinal);
            Assert.Contains("gym/Test-Server-Setup-1.1.0.exe[bytes=", downloads, StringComparison.Ordinal);
        }

        [Fact]
        public async Task A_download_that_breaks_is_not_finished_where_the_switch_is_off()
        {
            files = release.Files("1.1.0");
            foreach (var (name, content) in files)
            {
                own[name] = content;
            }

            cuts = 3;
            secondSwitch = """{ "download": false }""";
            var admin = await AdminWithAddressesAsync();
            var status = await CheckAsync(admin);
            Assert.Equal(
                ((string?)null, UpdateErrors.NoConnection, "1.1.0", (UpdateDownloadDto?)null),
                (status.AvailableVersion, status.CheckError, status.UnfinishedVersion, status.Download));
            Assert.NotNull(status.NextCheckAt);
            Assert.DoesNotContain("gym/", Downloads(), StringComparison.Ordinal);

            // A clear "no" ends it: there is nothing to finish any more.
            own = Switch("""{ "download": false }""");
            Assert.Null((await CheckAsync(admin)).UnfinishedVersion);
        }

        [Fact]
        public async Task The_switch_takes_a_waiting_release_back_and_gives_it_again()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            var press = new StartUpdateRequest("1.1.0");
            Assert.Equal("1.1.0", (await CheckAsync(admin)).AvailableVersion);

            // The line is down: what was approved stays.
            ownIsDown = secondIsDown = true;
            var status = await CheckAsync(admin);
            Assert.Equal(("1.1.0", UpdateErrors.NoConnection), (status.AvailableVersion, status.CheckError));
            ownIsDown = secondIsDown = false;

            foreach (var off in new[] { """{ "download": false }""", "{" })
            {
                own = Switch(off);
                status = await CheckAsync(admin);
                Assert.Equal(((string?)null, "1.1.0"), (status.AvailableVersion, status.NotApprovedVersion));
                Assert.Equal(UpdateErrors.NotApproved, (await RefusedAsync(() => admin.StartUpdateAsync(press))).Code);

                // Still off while nobody answers.
                ownIsDown = secondIsDown = true;
                Assert.Null((await CheckAsync(admin)).AvailableVersion);
                ownIsDown = secondIsDown = false;
            }

            // The first address is gone: the switch of the second one says no as well.
            ownIsDown = true;
            secondSwitch = """{ "download": false }""";
            status = await CheckAsync(admin);
            Assert.Equal(((string?)null, "1.1.0"), (status.AvailableVersion, status.NotApprovedVersion));
            ownIsDown = false;
            secondSwitch = """{ "download": true }""";

            Assert.Null(fx.UpdateTask.Started);
            Downloads();
            own = Switch("""{ "download": true }""");
            status = await CheckAsync(admin);
            Assert.Equal(("1.1.0", (string?)null), (status.AvailableVersion, status.NotApprovedVersion));
            Assert.DoesNotContain(".exe", Downloads(), StringComparison.Ordinal); // it is still here
            Assert.True((await admin.StartUpdateAsync(press)).IsInstalling);

            // Off after the press: the update goes on, and the running version's setup is still there for the stations.
            own = Switch("""{ "download": false }""");
            Assert.True((await CheckAsync(admin)).IsInstalling);
        }

        [Fact]
        public async Task It_looks_at_seven_and_at_eight_only_when_seven_did_not_work()
        {
            files = release.Files("1.1.0");
            await AdminWithAddressesAsync();
            var clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 28, 6, 30, 0, TimeSpan.Zero));
            using var center = ActivatorUtilities.CreateInstance<UpdateCenter>(fx.Services, clock);
            async Task<int> LooksAtAsync(int day, int hour, int minute)
            {
                requests.Clear();
                clock.Set(new DateTimeOffset(2026, 12, day, hour, minute, 10, TimeSpan.Zero));
                await center.CheckIfDueAsync(CancellationToken.None);
                return requests.Count(r => r == "own/switch.json");
            }

            // The start of the PC, and before the time: nothing.
            Assert.Equal(0, await LooksAtAsync(28, 6, 30));

            // 07:00 fails, 08:00 works.
            ownIsDown = secondIsDown = true;
            Assert.Equal(1, await LooksAtAsync(28, 7, 0));
            Assert.Equal(UpdateErrors.NoConnection, center.GetStatus().CheckError);
            ownIsDown = secondIsDown = false;
            Assert.Equal(0, await LooksAtAsync(28, 7, 1));
            Assert.Equal(0, await LooksAtAsync(28, 7, 30));
            Assert.Equal(1, await LooksAtAsync(28, 8, 0));
            Assert.Equal("1.1.0", center.GetStatus().AvailableVersion);
            Assert.Equal(0, await LooksAtAsync(28, 8, 1));

            // A clear "no" at 07:00 needs no second look.
            own = Switch("""{ "download": false }""");
            Assert.Equal(1, await LooksAtAsync(29, 7, 0));
            Assert.Null(center.GetStatus().AvailableVersion);
            Assert.Equal(0, await LooksAtAsync(29, 8, 0));

            // On at 10:00: nothing until the next day.
            Assert.Equal(0, await LooksAtAsync(30, 10, 0));
            Assert.Equal(1, await LooksAtAsync(31, 7, 0));
        }

        [Fact]
        public async Task A_download_cut_at_seven_goes_on_at_eight()
        {
            files = release.Files("1.1.0");
            await AdminWithAddressesAsync();
            var clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 28, 7, 0, 10, TimeSpan.Zero));
            using var center = ActivatorUtilities.CreateInstance<UpdateCenter>(fx.Services, clock);
            cuts = 3; // the tries of one look: 180,000 of the 200,000 bytes
            await center.CheckIfDueAsync(CancellationToken.None);
            var status = center.GetStatus();
            Assert.Equal(((string?)null, UpdateErrors.NoConnection), (status.AvailableVersion, status.CheckError));
            Assert.Equal(("1.1.0", (DateTime?)new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc)), (status.UnfinishedVersion, status.NextCheckAt));

            Downloads();
            clock.Set(new DateTimeOffset(2026, 12, 28, 8, 0, 10, TimeSpan.Zero));
            await center.CheckIfDueAsync(CancellationToken.None);
            status = center.GetStatus();
            Assert.Equal(("1.1.0", (string?)null), (status.AvailableVersion, status.UnfinishedVersion));
            Assert.Equal(new DateTime(2026, 12, 29, 7, 0, 0, DateTimeKind.Utc), status.NextCheckAt);
            Assert.Contains("gym/Test-Server-Setup-1.1.0.exe[bytes=", Downloads(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task The_button_works_at_any_hour()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            await CheckAsync(admin);
            foreach (var hour in new[] { 0, 3, 7, 12, 18, 23 })
            {
                var clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 28, hour, 0, 0, TimeSpan.Zero));
                using var center = ActivatorUtilities.CreateInstance<UpdateCenter>(fx.Services, clock);
                Assert.Equal("1.1.0", center.GetStatus().AvailableVersion);
            }

            Assert.True((await (await fx.ReceptionAsync()).StartUpdateAsync(new StartUpdateRequest("1.1.0"))).IsInstalling);
        }

        [Fact]
        public async Task The_times_are_the_gyms_to_change_and_the_rest_of_the_file_stays()
        {
            var admin = await fx.AdminAsync();
            Assert.Equal(new UpdateSettingsDto(new TimeOnly(7, 0), new TimeOnly(8, 0)), await admin.GetUpdateSettingsAsync());

            // The file of the earlier build, with fields this version does not know.
            await WriteSettingsAsync("""{ "time": "05:15", "addresses": ["https://a.example.com/x"], "buttonFrom": "22:00", "buttonUntil": "06:30" }""");
            Assert.Equal(new UpdateSettingsDto(new TimeOnly(5, 15), new TimeOnly(6, 15)), await admin.GetUpdateSettingsAsync());

            Assert.Equal(
                new UpdateSettingsDto(new TimeOnly(4, 30), new TimeOnly(9, 0)),
                await admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(4, 30), new TimeOnly(9, 0))));
            Assert.Equal(
                new UpdateSettingsDto(new TimeOnly(4, 45), new TimeOnly(9, 0)),
                await admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(4, 45))));
            using var stored = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(fx.DataPath, UpdateSettings.FileName)));
            var root = stored.RootElement;
            Assert.Equal(("04:45", "09:00"), (root.GetProperty("time").GetString(), root.GetProperty("secondTime").GetString()));
            Assert.Equal("https://a.example.com/x", root.GetProperty("addresses")[0].GetString());
            Assert.Equal("22:00 06:30", $"{root.GetProperty("buttonFrom").GetString()} {root.GetProperty("buttonUntil").GetString()}");
        }

        [Fact]
        public async Task The_address_is_in_no_answer_and_in_no_log()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            var host = new Uri(Host).Authority;
            var log = new RecordedLog();
            using var center = ActivatorUtilities.CreateInstance<UpdateCenter>(fx.Services, log);
            var answers = new List<string>();
            async Task LookAsync(string? error)
            {
                await center.CheckAsync(CancellationToken.None);
                Assert.Equal(error, center.GetStatus().CheckError);
                foreach (var part in new[] { "status", "settings" })
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, $"api/updates/{part}");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
                    using var answer = await fx.CreateClient().SendAsync(request);
                    Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
                    answers.Add(await answer.Content.ReadAsStringAsync());
                }
            }

            ownIsDown = secondIsDown = true;
            await LookAsync(UpdateErrors.NoConnection);
            ownIsDown = secondIsDown = false;
            own = Switch("{");
            await LookAsync(UpdateErrors.BadSwitch);
            own = Switch("""{ "download": false }""");
            await LookAsync(null);
            own = Switch("""{ "download": true }""");
            await LookAsync(null);

            // Nobody listens at the first address at all: the message of .NET has the address in it.
            await WriteSettingsAsync($$"""{ "addresses": ["http://127.0.0.1:1/own/", "{{Host}}/gym/"] }""");
            await LookAsync(null);
            await WriteSettingsAsync("""{ "addresses": ["http://127.0.0.1:1/own/", "http://127.0.0.1:1/gym/"] }""");
            await LookAsync(UpdateErrors.NoConnection);

            Assert.Contains(log.Lines, line => line.Contains("address 1", StringComparison.Ordinal));
            Assert.Contains(log.Lines, line => line.Contains("address 2", StringComparison.Ordinal));
            Assert.All(log.Lines.Concat(answers), text =>
            {
                Assert.DoesNotContain(host, text, StringComparison.Ordinal);
                Assert.DoesNotContain("127.0.0.1", text, StringComparison.Ordinal);
                Assert.DoesNotContain("http:", text, StringComparison.Ordinal);
            });
        }

        [Fact]
        public async Task An_address_that_cannot_be_used_is_left_out()
        {
            files = release.Files("1.1.0");
            secondSwitch = null;
            var admin = await fx.AdminAsync();
            await WriteSettingsAsync($$"""{ "addresses": ["htp:/own", "{{Host}}/gym/"] }""");
            Assert.Null((await CheckAsync(admin)).AvailableVersion);
            secondSwitch = """{ "download": true }""";
            Assert.Equal("1.1.0", (await CheckAsync(admin)).AvailableVersion);
        }

        /// <summary>Everything the server's side of the update writes to the log.</summary>
        private sealed class RecordedLog : ILogger<UpdateCenter>
        {
            public ConcurrentQueue<string> Lines { get; } = new();

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Lines.Enqueue($"{formatter(state, exception)} {exception}");
        }

        [Fact]
        public async Task While_a_version_is_tried_a_sale_waits_on_its_station_and_nothing_is_lost()
        {
            var admin = await fx.AdminAsync();
            var (_, cashier) = await fx.StaffAsync(StaffRole.Cashier);
            var product = await admin.NewProductAsync(price: 2m, stock: 10);
            var station = await StationHarness.OpenAsync(fx, ModelScope.Cafeteria, "Cafeteria U");
            try
            {
                await station.LoginAsync(cashier.Username!, ApiFactory.StaffPassword);
                await station.Api.OpenShiftAsync(new OpenShiftRequest("Cafeteria U", 20m));

                folders.Create();
                await File.WriteAllTextAsync(folders.Hold, "");
                var refused = await RefusedAsync(() => admin.GetPlansAsync());
                Assert.Equal((HttpStatusCode.ServiceUnavailable, "update_running"), (refused.StatusCode, refused.Code));
                Assert.Equal(HttpStatusCode.OK, (await fx.CreateClient().GetAsync(new Uri("health", UriKind.Relative))).StatusCode);

                var receipt = await station.Api.CreateSaleAsync(new CreateSaleRequest("Cafeteria U", [new(product.Id, 3)]));
                Assert.True(receipt.IsProvisional);
                Assert.Equal(1, station.Api.Sync.PendingCount);

                File.Delete(folders.Hold);
                Assert.True(await station.Api.Sync.SyncNowAsync());
                Assert.Equal(0, station.Api.Sync.PendingCount);
                Assert.Single(await admin.GetSalesAsync(), s => s.LocalNumber == receipt.LocalNumber);
            }
            finally
            {
                await station.DisposeAsync();
                station.DeleteFiles();
            }
        }
    }
}

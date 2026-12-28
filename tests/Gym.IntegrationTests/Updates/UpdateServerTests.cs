using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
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
    /// <summary>The server's side of the one-press update on the real API: 1.0.0 is installed, two update addresses, a throwaway key.</summary>
    public sealed class UpdateServerTests : IAsyncLifetime
    {
        private readonly TestRelease release = new();
        private readonly string app = TestRelease.NewAppFolder();
        private readonly UpdateFolders folders;
        private readonly ApiFactory fx;
        private WebApplication? web;
        private Dictionary<string, byte[]> files = [];

        public UpdateServerTests()
        {
            folders = new UpdateFolders(app, SetupRole.Server);
            Directory.CreateDirectory(Path.Combine(app, "Setup"));
            Directory.CreateDirectory(Path.Combine(app, "Updater"));
            File.WriteAllText(folders.InstalledUpdater, "updater");
            JsonFile.Write(Path.Combine(app, "Setup", ProductInfo.FileName), release.Product, UpdateJson.Default.ProductInfo);
            fx = new ApiFactory { UpdateAppPath = app, UpdateVersion = "1.0.0" };
        }

        private string Address => web!.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() + "/gym/";

        public async Task InitializeAsync()
        {
            await fx.InitializeAsync();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            web = builder.Build();
            web.MapGet("/gym/{name}", (string name) => files.TryGetValue(name, out var bytes)
                ? Results.Bytes(bytes, "application/octet-stream", enableRangeProcessing: true)
                : Results.NotFound());
            await web.StartAsync();
        }

        public async Task DisposeAsync()
        {
            await web!.DisposeAsync();
            await ((IAsyncLifetime)fx).DisposeAsync();
            release.Dispose();
            Directory.Delete(app, recursive: true);
        }

        private async Task<GymApiClient> AdminWithAddressesAsync()
        {
            var admin = await fx.AdminAsync();
            await admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(6, 0), ["http://127.0.0.1:9/nobody/", Address]));
            return admin;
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
        public async Task A_dead_first_address_then_the_button_and_one_press()
        {
            files = release.Files("1.1.0");
            var admin = await AdminWithAddressesAsync();
            var before = await admin.GetUpdateStatusAsync();
            Assert.Equal(("1.0.0", (string?)null, true, false), (before.CurrentVersion, before.AvailableVersion, before.IsOn, before.IsInstalling));
            Assert.Equal("update_changed", (await RefusedAsync(() => admin.StartUpdateAsync(new StartUpdateRequest("1.1.0")))).Code);

            var status = await CheckAsync(admin);
            Assert.Equal(("1.1.0", (string?)null), (status.AvailableVersion, status.CheckError));
            Assert.NotNull(status.LastGoodCheckAt);

            // Only for the version the button showed; every app hears it; then the SYSTEM task has it.
            Assert.Equal("update_changed", (await RefusedAsync(() => admin.StartUpdateAsync(new StartUpdateRequest("1.2.0")))).Code);
            var cashier = await fx.CashierAsync();
            await using var live = new GymLiveConnection(fx.Server.BaseAddress, () => Task.FromResult(cashier.AccessToken), options =>
            {
                options.HttpMessageHandlerFactory = _ => fx.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            });
            var starting = new TaskCompletionSource<UpdateStartingEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            live.UpdateStarting += e => starting.TrySetResult(e);
            await live.StartAsync();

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

        [Fact]
        public async Task The_addresses_and_the_hour_are_the_gyms_to_change()
        {
            var admin = await fx.AdminAsync();
            var settings = await admin.GetUpdateSettingsAsync();
            Assert.Equal(new TimeOnly(6, 0), settings.Time);
            Assert.Equal(["https://updates.example.com/"], settings.Addresses);

            settings = await admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(4, 30), ["https://a.example.com/x", " ", "https://b.example.com/"]));
            Assert.Equal((new TimeOnly(4, 30), "https://a.example.com/x/ https://b.example.com/"), (settings.Time, string.Join(' ', settings.Addresses)));
            using (var stored = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(fx.DataPath, UpdateSettings.FileName))))
            {
                Assert.Equal("04:30", stored.RootElement.GetProperty("time").GetString());
            }

            foreach (var bad in new[] { "ftp://a.example.com/", "https://user:password@a.example.com/", "https://a.example.com/?token=x", "nothing" })
            {
                Assert.Equal("update_address_invalid", (await RefusedAsync(() => admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(6, 0), [bad])))).Code);
            }

            settings = await admin.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(new TimeOnly(4, 30), []));
            Assert.Equal(["https://updates.example.com/"], settings.Addresses);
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

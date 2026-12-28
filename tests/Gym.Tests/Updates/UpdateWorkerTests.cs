using System.Runtime.CompilerServices;
using System.Text.Json;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>
/// The steps of an update on a made-up PC that can lose its power at any step. Whatever happens, the PC ends with one
/// version that works, with every sale the server ever confirmed.
/// </summary>
public sealed class UpdateWorkerTests
{
    private const string Old = "1.0.0";
    private const string New = "1.1.0";

    [Fact]
    public void A_good_server_update_ends_with_the_new_version()
    {
        var pc = new FakePc(SetupRole.Server);
        pc.RunToTheEnd();
        pc.AssertUpdated();
        Assert.Equal(UpdateOutcome.Succeeded, pc.Result!.Outcome);
        Assert.Null(pc.Result.Error);
        Assert.Equal(1, pc.AppsOpened);
    }

    [Fact]
    public void A_good_station_update_never_touches_a_database()
    {
        var pc = new FakePc(SetupRole.Station);
        pc.RunToTheEnd();
        pc.AssertUpdated();
        Assert.Equal(0, pc.DatabaseCopies);
        Assert.False(pc.WasEverHeld);
    }

    [Fact]
    public void A_station_whose_camera_runtime_failed_is_updated()
    {
        var pc = new FakePc(SetupRole.Station) { NewSetupExitCode = 22 };
        pc.RunToTheEnd();
        pc.AssertUpdated();
    }

    [Theory]
    [InlineData(SetupRole.Server)]
    [InlineData(SetupRole.Station)]
    public void A_setup_that_is_not_the_signed_one_never_runs(SetupRole role)
    {
        var pc = new FakePc(role) { CheckFails = new UpdateException(UpdateErrors.BadFile, "changed") };
        pc.RunToTheEnd();
        pc.AssertOldVersion();
        Assert.Equal(UpdateOutcome.Cancelled, pc.Result!.Outcome);
        Assert.Equal(UpdateErrors.BadFile, pc.Result.Error);
        Assert.Equal(0, pc.NewSetupRuns);
        Assert.False(pc.WasEverHeld);
    }

    [Fact]
    public void Without_a_database_copy_nothing_is_installed()
    {
        var pc = new FakePc(SetupRole.Server) { CopyFails = true };
        pc.RunToTheEnd();
        pc.AssertOldVersion();
        Assert.Equal(UpdateOutcome.Cancelled, pc.Result!.Outcome);
        Assert.Equal(0, pc.NewSetupRuns);
    }

    [Theory]
    [InlineData(SetupRole.Server)]
    [InlineData(SetupRole.Station)]
    public void A_setup_that_fails_is_rolled_back(SetupRole role)
    {
        var pc = new FakePc(role) { NewSetupExitCode = 4 };
        pc.RunToTheEnd();
        pc.AssertOldVersion();
        Assert.Equal(UpdateOutcome.RolledBack, pc.Result!.Outcome);
        Assert.Equal(UpdateErrors.SetupFailed, pc.Result.Error);
        Assert.Equal(1, pc.AppsOpened);
    }

    [Fact]
    public void A_migration_that_fails_half_way_brings_the_old_database_back()
    {
        var pc = new FakePc(SetupRole.Server) { MigrationFails = true };
        pc.RunToTheEnd();
        pc.AssertOldVersion();
        Assert.Equal(UpdateOutcome.RolledBack, pc.Result!.Outcome);
        Assert.Equal(1, pc.DatabaseRestores);
    }

    [Fact]
    public void A_rollback_that_never_works_gives_up_and_says_so()
    {
        var pc = new FakePc(SetupRole.Server) { MigrationFails = true, OldSetupExitCode = 5 };
        pc.RunToTheEnd();
        Assert.Equal(UpdateOutcome.RollbackFailed, pc.Result!.Outcome);
        Assert.False(pc.IsHeld);
        Assert.True(pc.TaskIsGone);
    }

    [Fact]
    public void Work_taken_after_the_server_let_itself_go_is_never_undone()
    {
        // The updater was gone for so long that the held server opened again (UpdateHold), then the update went on.
        var pc = new FakePc(SetupRole.Server) { MigrationFails = true, PowerCutBefore = ["RunPreviousSetup"] };
        pc.RunUntilPowerCut();
        pc.LetGo();
        pc.RunToTheEnd();
        Assert.Equal(0, pc.DatabaseRestores);
    }

    /// <summary>Every step, for every kind of update, with one power cut and with two.</summary>
    [Theory]
    [InlineData(SetupRole.Server, false, 0)]
    [InlineData(SetupRole.Server, true, 0)]
    [InlineData(SetupRole.Server, false, 4)]
    [InlineData(SetupRole.Station, false, 0)]
    [InlineData(SetupRole.Station, false, 4)]
    public void A_power_cut_at_any_step_never_leaves_the_pc_broken(SetupRole role, bool migrationFails, int exitCode)
    {
        FakePc Pc() => new(role) { MigrationFails = migrationFails, NewSetupExitCode = exitCode };
        var whole = Pc();
        whole.RunToTheEnd();
        Assert.True(whole.Steps > 8);
        for (var first = 1; first <= whole.Steps; first++)
        {
            for (var second = 0; second <= whole.Steps + 5; second++)
            {
                var pc = Pc();
                pc.PowerCutAt = second == 0 ? [first] : [first, first + second];
                pc.RunToTheEnd();
                try
                {
                    if (pc.Result!.Outcome == UpdateOutcome.Succeeded)
                    {
                        Assert.False(migrationFails || exitCode != 0);
                        pc.AssertUpdated();
                    }
                    else
                    {
                        Assert.NotEqual(UpdateOutcome.RollbackFailed, pc.Result.Outcome);
                        pc.AssertOldVersion();
                    }
                }
                catch (Exception ex)
                {
                    throw new Xunit.Sdk.XunitException($"Power cut at step {first}{(second > 0 ? $" and {first + second}" : "")}: {ex.Message}\n{string.Join('\n', pc.Trace)}");
                }
            }
        }
    }

    private sealed class PowerCut : Exception;

    private sealed class FakePc : IUpdateMachine
    {
        private readonly SetupRole role;
        private string job;
        private bool off;

        // The disk
        private string installed = Old;
        private (string Schema, int Sales) database = (Old, 0);
        private (string Schema, int Sales)? copy;
        private bool keptOldSetup;

        // Running now
        private bool serverRuns = true;
        private int confirmedSales;
        private readonly List<string> broken = [];

        public FakePc(SetupRole role)
        {
            this.role = role;
            job = JsonSerializer.Serialize(
                new UpdateJob { Id = "1", Role = role, From = Old, To = New, CreatedAt = DateTimeOffset.UnixEpoch }, UpdateJson.Default.UpdateJob);
        }

        public UpdateException? CheckFails { get; init; }

        public bool CopyFails { get; init; }

        public int NewSetupExitCode { get; init; }

        public int OldSetupExitCode { get; init; }

        public bool MigrationFails { get; init; }

        public int[] PowerCutAt { get; set; } = [];

        public string[] PowerCutBefore { get; set; } = [];

        public int Steps { get; private set; }

        public List<string> Trace { get; } = [];

        public UpdateResult? Result { get; private set; }

        public int NewSetupRuns { get; private set; }

        public int DatabaseCopies { get; private set; }

        public int DatabaseRestores { get; private set; }

        public int AppsOpened { get; private set; }

        public bool IsHeld { get; private set; }

        public bool WasEverHeld { get; private set; }

        public bool TaskIsGone { get; private set; }

        public bool ServerIsHeld
        {
            get
            {
                Step(nameof(ServerIsHeld));
                return IsHeld;
            }
        }

        public void LetGo() => IsHeld = false;

        /// <summary>The scheduled task: starts the updater again after every power cut.</summary>
        public void RunToTheEnd()
        {
            for (var start = 0; !TaskIsGone; start++)
            {
                Assert.True(start < 20, "The update never ends.");
                RunUntilPowerCut();
            }
        }

        public void RunUntilPowerCut()
        {
            off = false;
            StartServerIfItCan();
            try
            {
                new UpdateWorker(this, TimeProvider.System).Run(JsonSerializer.Deserialize(job, UpdateJson.Default.UpdateJob)!);
            }
            catch (PowerCut)
            {
                Trace.Add("-- power cut --");
                serverRuns = false;
            }
        }

        public void AssertUpdated()
        {
            Assert.Equal(New, installed);
            AssertWorks(New);
        }

        public void AssertOldVersion()
        {
            Assert.Equal(Old, installed);
            AssertWorks(Old);
        }

        private void AssertWorks(string schema)
        {
            Assert.Empty(broken);
            Assert.False(IsHeld);
            Assert.True(TaskIsGone);
            if (role == SetupRole.Server)
            {
                Assert.True(serverRuns);
                Assert.Equal(schema, database.Schema);
                Assert.Equal(confirmedSales, database.Sales);
            }
        }

        /// <summary>One step: the stations sell whenever the server lets them, and the power may go before it.</summary>
        private void Step(string name)
        {
            if (off)
            {
                throw new PowerCut();
            }

            if (serverRuns && !IsHeld)
            {
                database.Sales++;
                confirmedSales++;
            }

            Steps++;
            Trace.Add($"{Steps} {name} (installed {installed}, database {database}, held {IsHeld}, runs {serverRuns})");
            if (PowerCutAt.Contains(Steps) || PowerCutBefore.Contains(name))
            {
                PowerCutBefore = [];
                off = true;
                throw new PowerCut();
            }
        }

        private void StartServerIfItCan()
        {
            serverRuns = installed == Old ? database.Schema == Old : installed == New && !MigrationFails;
            if (role == SetupRole.Server && installed == New)
            {
                database.Schema = MigrationFails ? "half" : New;
            }
        }

        /// <summary>The worker catches every exception of a step, so a broken rule is kept and shown at the end.</summary>
        private void Rule(bool kept, [CallerArgumentExpression(nameof(kept))] string rule = "")
        {
            if (!kept)
            {
                broken.Add($"step {Steps}: {rule}");
            }
        }

        public void Log(string message)
        {
            if (off)
            {
                throw new PowerCut();
            }

            Trace.Add("   " + message);
        }

        public void SaveJob(UpdateJob current)
        {
            Step(nameof(SaveJob) + " " + current.Phase);
            job = JsonSerializer.Serialize(current, UpdateJson.Default.UpdateJob);
        }

        public void SaveResult(UpdateResult result)
        {
            Step(nameof(SaveResult));
            Result = result;
        }

        public void CheckSetup(UpdateJob current)
        {
            Step(nameof(CheckSetup));
            if (CheckFails is not null)
            {
                throw CheckFails;
            }
        }

        public void KeepPreviousSetup(UpdateJob current)
        {
            Step(nameof(KeepPreviousSetup));
            keptOldSetup = true;
        }

        public void RememberApps(UpdateJob current) => Step(nameof(RememberApps));

        public void HoldServer()
        {
            Step(nameof(HoldServer));
            IsHeld = WasEverHeld = true;
        }

        public void ReleaseServer()
        {
            Step(nameof(ReleaseServer));
            IsHeld = false;
        }

        public void StopServer()
        {
            Step(nameof(StopServer));
            serverRuns = false;
        }

        public void StartServer()
        {
            Step(nameof(StartServer));
            StartServerIfItCan();
        }

        public string CopyDatabase(UpdateJob current)
        {
            Step(nameof(CopyDatabase));
            Rule(!serverRuns);
            if (CopyFails)
            {
                throw new IOException("disk full");
            }

            DatabaseCopies++;
            copy = database;
            return "copy.dump";
        }

        public void RestoreDatabase(UpdateJob current)
        {
            Step(nameof(RestoreDatabase));
            Rule(!serverRuns);
            Rule(IsHeld);
            DatabaseRestores++;
            database = copy!.Value;
        }

        public int RunNewSetup(UpdateJob current)
        {
            Step(nameof(RunNewSetup));
            Rule(keptOldSetup);
            Rule(role == SetupRole.Station || (copy is not null && IsHeld));
            NewSetupRuns++;
            serverRuns = false;
            installed = "half";
            Step(nameof(RunNewSetup) + " half way");
            if (NewSetupExitCode is not (0 or 22))
            {
                return NewSetupExitCode;
            }

            installed = New;
            StartServerIfItCan();
            Step(nameof(RunNewSetup) + " done");
            return MigrationFails ? 20 : NewSetupExitCode;
        }

        public int RunPreviousSetup(UpdateJob current)
        {
            Step(nameof(RunPreviousSetup));
            Rule(keptOldSetup);
            serverRuns = false;
            installed = "half";
            Step(nameof(RunPreviousSetup) + " half way");
            if (OldSetupExitCode == 0)
            {
                installed = Old;
            }

            return OldSetupExitCode;
        }

        public bool IsWorking(ReleaseVersion version, SetupRole setupRole)
        {
            Step(nameof(IsWorking));
            return installed == version.ToString() && (setupRole == SetupRole.Station || serverRuns);
        }

        public void OpenApps(UpdateJob current)
        {
            Step(nameof(OpenApps));
            Rule(job.Contains("Finished", StringComparison.OrdinalIgnoreCase));
            AppsOpened++;
        }

        public void CleanUp(UpdateJob current)
        {
            Step(nameof(CleanUp));
            keptOldSetup = false;
            TaskIsGone = true;
        }
    }
}

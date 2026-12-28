namespace Gym.Updates;

/// <summary>What the update steps do to the PC. Every method can be repeated: a power cut may come at any point.</summary>
public interface IUpdateMachine
{
    void Log(string message);

    void SaveJob(UpdateJob job);

    void SaveResult(UpdateResult result);

    /// <summary>Signature, product, newer than the installed version, SHA-256, free space, folder permissions. Throws.</summary>
    void CheckSetup(UpdateJob job);

    /// <summary>Puts the setup of the installed version aside for a rollback. Throws when there is none.</summary>
    void KeepPreviousSetup(UpdateJob job);

    /// <summary>Our apps that run now, so they can be opened again.</summary>
    void RememberApps(UpdateJob job);

    /// <summary>From now on the server answers only /health.</summary>
    void HoldServer();

    bool ServerIsHeld { get; }

    void ReleaseServer();

    void StopServer();

    void StartServer();

    /// <summary>Copies the whole database to a file and returns its path.</summary>
    string CopyDatabase(UpdateJob job);

    void RestoreDatabase(UpdateJob job);

    /// <summary>Runs the new setup, checked and held open while it runs; its exit code.</summary>
    int RunNewSetup(UpdateJob job);

    /// <summary>Runs the kept setup of the old version (the server is not started by it); its exit code.</summary>
    int RunPreviousSetup(UpdateJob job);

    /// <summary>Waits until this version is installed and, on the server PC, answers /health.</summary>
    bool IsWorking(ReleaseVersion version, SetupRole role);

    void OpenApps(UpdateJob job);

    /// <summary>Removes the job, the kept setup and the task that runs it.</summary>
    void CleanUp(UpdateJob job);
}

/// <summary>
/// The steps of one update on one PC, for both setups. Rules:
/// before <see cref="UpdatePhase.Installing"/> nothing is changed, so any problem just starts the old version again;
/// until <see cref="UpdatePhase.Committed"/> the server takes no work, so going back to the database copy loses nothing;
/// after it there is no way back. Every exception of a step is a problem of that step, and the update decides what follows.
/// A setup that was cut off (power) runs once more; one that failed is rolled back.
/// </summary>
public sealed class UpdateWorker(IUpdateMachine machine, TimeProvider clock)
{
    private const int MaxRuns = 3;

    /// <summary>The Station setup installed everything but the Visual C++ runtime: a warning, not a failure.</summary>
    private const int StationRuntimeWarning = 22;

    public void Run(UpdateJob job)
    {
        machine.Log($"Update {job.From} -> {job.To} ({job.Role}), step {job.Phase}.");
        if (job.Phase == UpdatePhase.Prepared)
        {
            Prepare(job);
        }

        if (job.Phase == UpdatePhase.Installing)
        {
            Install(job);
        }

        if (job.Phase == UpdatePhase.RollingBack)
        {
            RollBack(job);
        }

        if (job.Phase == UpdatePhase.Committed)
        {
            Commit(job);
        }

        if (job.Phase == UpdatePhase.Finished)
        {
            machine.CleanUp(job);
        }
    }

    private static bool IsServer(UpdateJob job) => job.Role == SetupRole.Server;

    private void Prepare(UpdateJob job)
    {
        try
        {
            job.PrepareRuns++;
            machine.SaveJob(job);
            if (job.PrepareRuns > MaxRuns)
            {
                throw new UpdateException(UpdateErrors.Interrupted, "The update was interrupted several times before it could start.");
            }

            machine.CheckSetup(job);
            machine.KeepPreviousSetup(job);
            machine.RememberApps(job);
            if (IsServer(job))
            {
                machine.HoldServer();
                machine.StopServer();
                job.DatabaseCopy = machine.CopyDatabase(job);
            }

            Enter(job, UpdatePhase.Installing);
        }
        catch (Exception ex)
        {
            Remember(job, ex, UpdateErrors.Failed);
            machine.Log("Nothing was changed: the installed version goes on.");
            if (IsServer(job))
            {
                machine.ReleaseServer();
                Try(machine.StartServer);
            }

            Finish(job, UpdateOutcome.Cancelled);
        }
    }

    private void Install(UpdateJob job)
    {
        if (job.InstallRuns >= 2)
        {
            Remember(job, new UpdateException(UpdateErrors.Interrupted, "The setup was interrupted twice."), UpdateErrors.Interrupted);
            Enter(job, UpdatePhase.RollingBack);
            return;
        }

        try
        {
            job.InstallRuns++;
            machine.SaveJob(job);
            var code = machine.RunNewSetup(job);
            if (code != 0 && !(code == StationRuntimeWarning && !IsServer(job)))
            {
                throw new UpdateException(UpdateErrors.SetupFailed, $"The setup of {job.To} ended with code {code}.");
            }

            if (!machine.IsWorking(ReleaseVersion.Parse(job.To), job.Role))
            {
                throw new UpdateException(UpdateErrors.ServerNotHealthy, $"Version {job.To} was installed but does not work.");
            }

            Enter(job, UpdatePhase.Committed);
        }
        catch (Exception ex)
        {
            Remember(job, ex, UpdateErrors.SetupFailed);
            Enter(job, UpdatePhase.RollingBack);
        }
    }

    private void Commit(UpdateJob job)
    {
        if (IsServer(job))
        {
            machine.ReleaseServer();
        }

        Finish(job, UpdateOutcome.Succeeded);
    }

    private void RollBack(UpdateJob job)
    {
        while (true)
        {
            job.RollbackRuns++;
            machine.SaveJob(job);
            if (job.RollbackRuns > MaxRuns)
            {
                // Better a server that may still work than none; the copy of the database is kept.
                if (IsServer(job))
                {
                    machine.ReleaseServer();
                    Try(machine.StartServer);
                }

                Finish(job, UpdateOutcome.RollbackFailed);
                return;
            }

            try
            {
                machine.Log($"Putting version {job.From} back (try {job.RollbackRuns}).");
                var code = machine.RunPreviousSetup(job);
                if (code != 0 && !(code == StationRuntimeWarning && !IsServer(job)))
                {
                    throw new UpdateException(UpdateErrors.SetupFailed, $"The setup of {job.From} ended with code {code}.");
                }

                if (IsServer(job))
                {
                    RestoreDatabase(job);
                    machine.StartServer();
                }

                if (!machine.IsWorking(ReleaseVersion.Parse(job.From), job.Role))
                {
                    throw new UpdateException(UpdateErrors.ServerNotHealthy, $"Version {job.From} was put back but does not work.");
                }

                if (IsServer(job))
                {
                    machine.ReleaseServer();
                }

                Finish(job, UpdateOutcome.RolledBack);
                return;
            }
            catch (Exception ex)
            {
                machine.Log($"Going back did not work: {ex.Message}");
            }
        }
    }

    private void RestoreDatabase(UpdateJob job)
    {
        if (job.DatabaseCopy is null || job.DatabaseRestored)
        {
            return;
        }

        if (!machine.ServerIsHeld)
        {
            // The server let itself go (the updater was gone for an hour): work arrived since the copy, so it stays.
            machine.Log("The server took work since the copy of the database: the database stays as it is.");
            return;
        }

        machine.RestoreDatabase(job);
        job.DatabaseRestored = true;
        machine.SaveJob(job);
    }

    private void Enter(UpdateJob job, UpdatePhase phase)
    {
        job.Phase = phase;
        machine.SaveJob(job);
        machine.Log($"Step {phase}.");
    }

    private void Finish(UpdateJob job, UpdateOutcome outcome)
    {
        machine.SaveResult(new UpdateResult
        {
            From = job.From,
            To = job.To,
            Outcome = outcome,
            At = clock.GetLocalNow(),
            Error = job.Error,
            Message = job.Message,
            DatabaseCopy = job.DatabaseCopy,
        });
        machine.Log($"Update {job.From} -> {job.To}: {outcome}{(job.Message is null ? "." : $" ({job.Message})")}");

        // Finished first: an app that starts while an update runs says so and closes again (UpdateNotice.IsUpdating).
        Enter(job, UpdatePhase.Finished);
        Try(() => machine.OpenApps(job));
    }

    private void Remember(UpdateJob job, Exception ex, string otherCode)
    {
        job.Error = ex is UpdateException update ? update.Code : otherCode;
        job.Message = ex.Message;
        machine.Log($"PROBLEM: {ex.Message}");
    }

    private void Try(Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            machine.Log($"PROBLEM (going on): {ex.Message}");
        }
    }
}

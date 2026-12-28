using Gym.Updates;
using Microsoft.Extensions.Options;

namespace Gym.Api.Updates;

/// <summary>
/// While the updater tries a new version (its "hold" file exists) this server answers only <c>/health</c>; everything else
/// gets 503, which the stations treat as "server away": their work waits in the outbox. So nothing can be entered that a
/// rollback to the database copy would lose. The updater removes the file when the version stays or the old one is back.
/// Should the updater itself be gone for an hour, the server lets itself go.
/// </summary>
internal sealed class UpdateHold(IOptions<UpdateOptions> options, TimeProvider clock, ILogger<UpdateHold> logger)
{
    private static readonly TimeSpan UpdaterGone = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan OwnStart = TimeSpan.FromMinutes(10);

    private readonly string file = new UpdateFolders(options.Value.ResolvedAppPath, SetupRole.Server).Hold;
    private readonly DateTimeOffset startedAt = clock.GetUtcNow();

    public bool IsHeld()
    {
        if (!File.Exists(file))
        {
            return false;
        }

        var now = clock.GetUtcNow();
        if (now - startedAt < OwnStart || now.UtcDateTime - File.GetLastWriteTimeUtc(file) < UpdaterGone)
        {
            return true;
        }

        try
        {
            File.Delete(file);
            logger.LogError("The updater did not finish and is gone: the server works again. See Updates\\server\\logs in the program folder.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The hold of the updater could not be removed.");
        }

        return false;
    }

    public async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        if (context.Request.Path.StartsWithSegments("/health") || !IsHeld())
        {
            await next();
            return;
        }

        context.Response.Headers.RetryAfter = "10";
        await Results.Problem(
            title: "The server is being updated.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: new Dictionary<string, object?> { ["code"] = "update_running" }).ExecuteAsync(context);
    }
}

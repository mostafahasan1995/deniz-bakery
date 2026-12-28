namespace Gym.Updates;

/// <summary>database-admin.json, written by the server setup (SYSTEM and administrators only).</summary>
public sealed record DatabaseAdmin
{
    public string Host { get; init; } = "localhost";

    public int Port { get; init; } = 5433;

    public string Username { get; init; } = "postgres";

    public string Password { get; init; } = "";

    public static DatabaseAdmin Load(string dataFolder) =>
        JsonFile.Read(Path.Combine(dataFolder, "database-admin.json"), UpdateJson.Default.DatabaseAdmin)
        ?? throw new UpdateException(UpdateErrors.Failed, "database-admin.json is missing or cannot be read.");
}

/// <summary>What /health answers.</summary>
public sealed record HealthAnswer
{
    public string? Status { get; init; }

    public string? Version { get; init; }
}

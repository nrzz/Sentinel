namespace Sentinel.IntegrationTests.Infrastructure;

/// <summary>
/// A test that needs a real PostgreSQL server (PostgreSQL__ConnectionString). On a developer machine
/// without one it is skipped with that reason; on CI (CI=true) a missing server is a failure, never a skip,
/// so these tests cannot silently stop running.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (FreshPostgresDatabase.ServerConnectionString() is not null)
        {
            return;
        }

        var onCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        if (!onCi)
        {
            Skip = $"{FreshPostgresDatabase.ConnectionStringVariable} is not set (no PostgreSQL server to test against).";
        }
    }
}

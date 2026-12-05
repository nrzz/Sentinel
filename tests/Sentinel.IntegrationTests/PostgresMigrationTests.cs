using Dapper;
using Sentinel.IntegrationTests.Infrastructure;

namespace Sentinel.IntegrationTests;

/// <summary>Every migration, run against a brand-new empty PostgreSQL database: what a first install does.</summary>
public sealed class PostgresMigrationTests : IClassFixture<FreshPostgresDatabase>
{
    private readonly FreshPostgresDatabase _database;

    public PostgresMigrationTests(FreshPostgresDatabase database)
    {
        _database = database;
    }

    [PostgresFact]
    public async Task EveryMigration_RunsAgainstAnEmptyDatabase_AndIsRecorded()
    {
        await _database.MigrateAsync();

        await using var connection = await _database.OpenConnectionAsync();
        var versions = (await connection.QueryAsync<long>("""SELECT "Version" FROM public."VersionInfo" ORDER BY "Version" """)).ToList();
        Assert.Equal([1L, 202607080001L], versions);

        var tables = (await connection.QueryAsync<string>(
            """
            SELECT table_schema || '.' || table_name FROM information_schema.tables
            WHERE table_schema IN ('identity', 'tenant', 'configuration', 'alerts', 'incidents', 'audit', 'plugins')
            """)).ToList();
        Assert.Contains("identity.users", tables);
        Assert.Contains("tenant.tenants", tables);
        Assert.Contains("tenant.api_keys", tables);
    }

    [PostgresFact]
    public async Task Migrating_AnAlreadyMigratedDatabase_ChangesNothing()
    {
        await _database.MigrateAsync();
        await _database.MigrateAsync();

        await using var connection = await _database.OpenConnectionAsync();
        var count = await connection.ExecuteScalarAsync<long>("""SELECT count(*) FROM public."VersionInfo" """);
        Assert.Equal(2, count);
    }

    [PostgresFact]
    public async Task JsonAndArrayColumns_DefaultToAnEmptyObjectAndAnEmptyArray()
    {
        await _database.MigrateAsync();
        await using var connection = await _database.OpenConnectionAsync();

        var defaults = (await connection.QueryAsync<(string Column, string Default)>(
            """
            SELECT table_schema || '.' || table_name || '.' || column_name, column_default
            FROM information_schema.columns
            WHERE data_type IN ('jsonb', 'ARRAY') AND column_default IS NOT NULL AND table_schema <> 'public'
            ORDER BY 1
            """)).ToDictionary(x => x.Column, x => x.Default);

        Assert.Equal("'{}'::jsonb", defaults["tenant.tenants.settings"]);
        Assert.Equal("'{}'::text[]", defaults["tenant.api_keys.scopes"]);
        Assert.Equal("'{}'::jsonb", defaults["plugins.plugin_settings.settings"]);
        Assert.Equal("'{}'::jsonb", defaults["audit.audit_events.details"]);

        // The defaults must also work when a row leaves the columns out.
        var tenantId = Guid.NewGuid();
        await connection.ExecuteAsync(
            """
            INSERT INTO tenant.tenants (id, name, slug, created_at, updated_at)
            VALUES (@Id, 'Defaults', 'defaults', now(), now())
            """,
            new { Id = tenantId });
        var settings = await connection.ExecuteScalarAsync<string>(
            "SELECT settings::text FROM tenant.tenants WHERE id = @Id", new { Id = tenantId });
        Assert.Equal("{}", settings);

        await connection.ExecuteAsync(
            """
            INSERT INTO tenant.api_keys (id, tenant_id, name, key_hash, key_prefix, created_at, updated_at)
            VALUES (@Id, @TenantId, 'k', 'hash', 'prefix', now(), now())
            """,
            new { Id = Guid.NewGuid(), TenantId = tenantId });
        var scopes = await connection.ExecuteScalarAsync<int>(
            "SELECT cardinality(scopes) FROM tenant.api_keys WHERE tenant_id = @TenantId", new { TenantId = tenantId });
        Assert.Equal(0, scopes);
    }
}

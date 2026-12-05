using FluentMigrator.Runner;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Sentinel.Infrastructure;
using Sentinel.Infrastructure.Persistence.PostgreSQL;
using IMigrationRunner = Sentinel.Infrastructure.Persistence.PostgreSQL.IMigrationRunner;

namespace Sentinel.IntegrationTests.Infrastructure;

/// <summary>
/// A brand-new, empty database on the PostgreSQL server named by the PostgreSQL__ConnectionString
/// environment variable (the one CI's postgres service provides). The database is created for one
/// test class and dropped afterwards, so a test sees exactly what a first install sees.
/// </summary>
public sealed class FreshPostgresDatabase : IAsyncLifetime
{
    public const string ConnectionStringVariable = "PostgreSQL__ConnectionString";

    private string? _adminConnectionString;
    private string? _databaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public ServiceProvider Services { get; private set; } = null!;

    public static string? ServerConnectionString() =>
        Environment.GetEnvironmentVariable(ConnectionStringVariable);

    public async Task InitializeAsync()
    {
        var server = ServerConnectionString()
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} is not set; the PostgreSQL tests need a server they may create databases on.");

        _databaseName = $"sentinel_it_{Guid.NewGuid():N}";
        _adminConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = "postgres", Pooling = false }.ConnectionString;
        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = _databaseName }.ConnectionString;

        await ExecuteAdminAsync($"CREATE DATABASE \"{_databaseName}\"");

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PostgreSQL:ConnectionString"] = ConnectionString,
                ["ClickHouse:ConnectionString"] = "Host=localhost;Port=8123;Database=sentinel;Username=default;Password=",
                ["Redis:ConnectionString"] = "localhost:6379",
                ["RabbitMQ:ConnectionString"] = "amqp://guest:guest@localhost:5672",
                ["Jwt:SecretKey"] = "integration-test-secret-key-min-32-chars-long",
                ["Jwt:Issuer"] = "sentinel",
                ["Jwt:Audience"] = "sentinel-api",
                ["Jwt:AccessTokenExpirationMinutes"] = "60",
                ["Jwt:RefreshTokenExpirationDays"] = "7",
                ["Security:SeedDefaultAdmin"] = "true",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddSentinelInfrastructure(configuration);
        Services = services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Runs every migration, as the API does on start.</summary>
    public async Task MigrateAsync() =>
        await Services.GetRequiredService<IMigrationRunner>().MigrateAsync();

    /// <summary>Migrates, then seeds the default tenant, roles and administrator, as the API does on start.</summary>
    public async Task MigrateAndSeedAsync()
    {
        await MigrateAsync();
        await Services.GetRequiredService<IDataSeeder>().SeedAsync();
    }

    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async Task DisposeAsync()
    {
        if (Services is not null)
        {
            await Services.DisposeAsync();
        }

        if (_databaseName is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAdminAsync($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
        }
    }

    private async Task ExecuteAdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

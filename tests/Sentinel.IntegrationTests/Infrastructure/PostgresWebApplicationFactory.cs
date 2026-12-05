using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Sentinel.IntegrationTests.Infrastructure;

/// <summary>
/// The real API, with its real PostgreSQL-backed services (users, tenants, authentication), pointed at one
/// database. The caller migrates and seeds that database first: the "Testing" environment skips the start-up
/// migration, as it does for <see cref="SentinelWebApplicationFactory"/>.
/// </summary>
public sealed class PostgresWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    public PostgresWebApplicationFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PostgreSQL:ConnectionString"] = _connectionString,
                ["ClickHouse:ConnectionString"] = "Host=localhost;Port=8123;Database=sentinel;Username=default;Password=",
                ["Redis:ConnectionString"] = "localhost:6379",
                ["RabbitMQ:ConnectionString"] = "amqp://guest:guest@localhost:5672",
                ["Jwt:SecretKey"] = "integration-test-secret-key-min-32-chars-long",
                ["Jwt:Issuer"] = "sentinel",
                ["Jwt:Audience"] = "sentinel-api",
                ["Jwt:AccessTokenExpirationMinutes"] = "60",
                ["Jwt:RefreshTokenExpirationDays"] = "7",
                ["Security:SeedDefaultAdmin"] = "true",
            });
        });
    }
}

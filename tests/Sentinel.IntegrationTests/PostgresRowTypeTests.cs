using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Sentinel.Infrastructure.Identity;
using Sentinel.Infrastructure.Persistence.PostgreSQL;
using Sentinel.IntegrationTests.Infrastructure;

namespace Sentinel.IntegrationTests;

/// <summary>
/// Every row type Dapper builds from a PostgreSQL query, read against a real, migrated and seeded database.
/// A type whose constructor does not match what Npgsql returns (timestamptz arrives as DateTime) or whose
/// columns do not map to its parameters fails here instead of answering 500 to a first-time user.
/// </summary>
public sealed class PostgresRowTypeTests : IClassFixture<FreshPostgresDatabase>
{
    private const string AdminEmail = "admin@sentinel.local";
    private const string AdminPassword = "Admin123!";

    private readonly FreshPostgresDatabase _database;

    public PostgresRowTypeTests(FreshPostgresDatabase database)
    {
        _database = database;
    }

    [PostgresFact]
    public async Task UserService_ReadsUsersWithTheirTimestamps()
    {
        await _database.MigrateAndSeedAsync();
        await using var scope = _database.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserService>();

        var list = await users.ListAsync(DataSeeder.DefaultTenantId);
        var admin = Assert.Single(list);
        Assert.Equal(AdminEmail, admin.Email);
        Assert.True(admin.CreatedAt > DateTimeOffset.UtcNow.AddHours(-1));

        var byId = await users.GetByIdAsync(DataSeeder.DefaultTenantId, DataSeeder.AdminUserId);
        Assert.NotNull(byId);
        Assert.Equal(admin.CreatedAt, byId.CreatedAt);
    }

    [PostgresFact]
    public async Task TenantService_ReadsTenantsAndMembers()
    {
        await _database.MigrateAndSeedAsync();
        await using var scope = _database.Services.CreateAsyncScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantService>();

        var list = await tenants.ListAsync();
        var tenant = Assert.Single(list);
        Assert.Equal(DataSeeder.DefaultTenantId, tenant.Id);
        Assert.Equal("{}", tenant.SettingsJson);
        Assert.True(tenant.CreatedAt > DateTimeOffset.UtcNow.AddHours(-1));

        var byId = await tenants.GetByIdAsync(DataSeeder.DefaultTenantId);
        Assert.NotNull(byId);
        Assert.Equal(tenant.UpdatedAt, byId.UpdatedAt);

        var members = await tenants.ListMembersAsync(DataSeeder.DefaultTenantId);
        var member = Assert.Single(members);
        Assert.Equal(AdminEmail, member.UserEmail);
        Assert.True(member.JoinedAt > DateTimeOffset.UtcNow.AddHours(-1));
    }

    [PostgresFact]
    public async Task AuthService_RefreshesASession()
    {
        await _database.MigrateAndSeedAsync();
        await using var scope = _database.Services.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var login = await auth.LoginAsync(AdminEmail, AdminPassword, null);
        Assert.NotNull(login);

        var refreshed = await auth.RefreshAsync(login.Tokens.RefreshToken);
        Assert.NotNull(refreshed);
        Assert.Equal(AdminEmail, refreshed.User.Email);
    }

    [PostgresFact]
    public async Task ApiKeyRepository_FindsAKeyByItsHash()
    {
        await _database.MigrateAndSeedAsync();
        var id = Guid.NewGuid();
        await using (var connection = await _database.OpenConnectionAsync())
        {
            await connection.ExecuteAsync(
                """
                INSERT INTO tenant.api_keys (id, tenant_id, name, key_hash, key_prefix, scopes, expires_at, created_at, updated_at)
                VALUES (@Id, @TenantId, 'ingest', 'hash-of-the-key', 'sent_abc', ARRAY['logs.write'], now() + interval '1 day', now(), now())
                """,
                new { Id = id, TenantId = DataSeeder.DefaultTenantId });
        }

        await using var scope = _database.Services.CreateAsyncScope();
        var keys = scope.ServiceProvider.GetRequiredService<IApiKeyRepository>();

        var key = await keys.FindByHashAsync("hash-of-the-key");
        Assert.NotNull(key);
        Assert.Equal(id, key.Id);
        Assert.Equal(DataSeeder.DefaultTenantId, key.TenantId);
        Assert.Equal(["logs.write"], key.Scopes);
        Assert.NotNull(key.ExpiresAt);

        await keys.UpdateLastUsedAsync(id);
        var used = await keys.FindByHashAsync("hash-of-the-key");
        Assert.NotNull(used?.LastUsedAt);
    }

    [PostgresFact]
    public async Task ListEndpoints_AnswerOkAgainstARealDatabase()
    {
        await _database.MigrateAndSeedAsync();
        await using var factory = new PostgresWebApplicationFactory(_database.ConnectionString);
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = AdminEmail, password = AdminPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var session = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var accessToken = session.RootElement.GetProperty("accessToken").GetString();
        var refreshToken = session.RootElement.GetProperty("refreshToken").GetString();

        client.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);
        client.DefaultRequestHeaders.Add("X-Tenant-ID", DataSeeder.DefaultTenantId.ToString());

        foreach (var path in new[] { "users", "tenants", $"tenants/{DataSeeder.DefaultTenantId}/members" })
        {
            var response = await client.GetAsync($"/api/v1/{path}");
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET /api/v1/{path} answered {(int)response.StatusCode}: {body}");
            using var json = JsonDocument.Parse(body);
            Assert.Equal(JsonValueKind.Array, json.RootElement.ValueKind);
            Assert.Equal(1, json.RootElement.GetArrayLength());
        }

        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });
        Assert.True(refresh.StatusCode == HttpStatusCode.OK, $"POST /api/v1/auth/refresh answered {(int)refresh.StatusCode}: {await refresh.Content.ReadAsStringAsync()}");
    }
}

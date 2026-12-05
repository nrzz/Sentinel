using Dapper;
using Sentinel.Domain.Identity;
using Sentinel.Infrastructure.Persistence.PostgreSQL;

namespace Sentinel.Infrastructure.Identity;

public sealed class ApiKeyRepository : IApiKeyRepository
{
    private readonly IPostgreSqlConnectionFactory _connectionFactory;

    public ApiKeyRepository(IPostgreSqlConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<ApiKey?> FindByHashAsync(string keyHash, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(cancellationToken);

        var row = await connection.QuerySingleOrDefaultAsync<ApiKeyRow>(
            """
            SELECT id AS Id, tenant_id AS TenantId, name AS Name, key_hash AS KeyHash, key_prefix AS KeyPrefix,
                   scopes AS Scopes, expires_at AS ExpiresAt, is_active AS IsActive,
                   created_by_user_id AS CreatedByUserId, last_used_at AS LastUsedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM tenant.api_keys
            WHERE key_hash = @KeyHash AND is_active = true
            """,
            new { KeyHash = keyHash });

        if (row is null)
        {
            return null;
        }

        if (row.ExpiresAt.HasValue && row.ExpiresAt.Value.ToDateTimeOffset() < DateTimeOffset.UtcNow)
        {
            return null;
        }

        return ApiKey.FromPersistence(
            row.Id,
            row.TenantId,
            row.Name,
            row.KeyHash,
            row.KeyPrefix,
            row.Scopes ?? [],
            row.ExpiresAt?.ToDateTimeOffset(),
            row.IsActive,
            row.CreatedByUserId,
            row.LastUsedAt?.ToDateTimeOffset(),
            row.CreatedAt.ToDateTimeOffset(),
            row.UpdatedAt.ToDateTimeOffset());
    }

    public async Task UpdateLastUsedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(
            """
            UPDATE tenant.api_keys
            SET last_used_at = @Now, updated_at = @Now
            WHERE id = @Id
            """,
            new { Id = id, Now = DateTimeOffset.UtcNow });
    }

    // Read through properties rather than a constructor: Npgsql reports a text[] column to Dapper as
    // System.Array and a timestamptz column as DateTime, and Dapper only fills a constructor whose
    // parameter types match exactly. Timestamps are converted to DateTimeOffset where the key is built.
    private sealed class ApiKeyRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string KeyHash { get; init; } = string.Empty;
        public string KeyPrefix { get; init; } = string.Empty;
        public string[]? Scopes { get; init; }
        public DateTime? ExpiresAt { get; init; }
        public bool IsActive { get; init; }
        public Guid? CreatedByUserId { get; init; }
        public DateTime? LastUsedAt { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime UpdatedAt { get; init; }
    }
}

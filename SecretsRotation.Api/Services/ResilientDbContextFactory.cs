using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SecretsRotation.Api.Data;
using System.Text.Json;

namespace SecretsRotation.Api.Services;

public class ResilientDbContextFactory(
    IAmazonSecretsManager secretsManager,
    ILogger<ResilientDbContextFactory> logger,
    IConfiguration configuration)
{
    private string? _cachedConnectionString;
    private DateTime _cacheExpiry = DateTime.MinValue;
    private readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        var connectionString = await GetConnectionStringAsync(cancellationToken: cancellationToken);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new AppDbContext(options);
    }

    public async Task<string> GetConnectionStringAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && _cachedConnectionString != null && DateTime.UtcNow < _cacheExpiry)
        {
            return _cachedConnectionString;
        }

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            // Double-check after acquiring lock
            if (!forceRefresh && _cachedConnectionString != null && DateTime.UtcNow < _cacheExpiry)
            {
                return _cachedConnectionString;
            }

            var secretName = configuration["AWS:SecretName"] ?? "Production/SecretsRotationDemo/RDS";
            logger.LogInformation("Fetching fresh credentials from Secrets Manager for secret: {SecretName}", secretName);

            var request = new GetSecretValueRequest
            {
                SecretId = secretName
            };

            var response = await secretsManager.GetSecretValueAsync(request, cancellationToken);

            // Use JsonElement to handle mixed types (port is a number, others are strings)
            var secret = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(response.SecretString)!;

            // Use NpgsqlConnectionStringBuilder to properly escape special characters in password
            var connBuilder = new NpgsqlConnectionStringBuilder
            {
                Host = secret["host"].ToString(),
                Port = secret["port"].GetInt32(),
                Database = secret["dbInstanceIdentifier"].ToString(),
                Username = secret["username"].ToString(),
                Password = secret["password"].ToString()
            };

            _cachedConnectionString = connBuilder.ConnectionString;
            _cacheExpiry = DateTime.UtcNow.Add(_cacheDuration);

            logger.LogInformation("Successfully refreshed database credentials. Cache expires at: {CacheExpiry}", _cacheExpiry);

            return _cachedConnectionString;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task InvalidateCacheAsync(CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Invalidating credentials cache due to authentication failure");
        _cacheExpiry = DateTime.MinValue;
        await GetConnectionStringAsync(forceRefresh: true, cancellationToken: cancellationToken);
    }
}

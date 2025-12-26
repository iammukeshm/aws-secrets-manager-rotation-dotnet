using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scalar.AspNetCore;
using SecretsRotation.Api.Data;
using SecretsRotation.Api.Models;
using SecretsRotation.Api.Services;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Register AWS Secrets Manager
builder.Services.AddDefaultAWSOptions(builder.Configuration.GetAWSOptions());
builder.Services.AddAWSService<IAmazonSecretsManager>();

// Register the resilient factory for runtime credential refresh
builder.Services.AddSingleton<ResilientDbContextFactory>();

// Configure DbContext based on environment
if (builder.Environment.IsDevelopment())
{
    // Use local connection string in development
    var localConnectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(localConnectionString));
}
else
{
    // Fetch credentials from Secrets Manager in production
    var serviceProvider = builder.Services.BuildServiceProvider();
    var secretsManager = serviceProvider.GetRequiredService<IAmazonSecretsManager>();
    var connectionString = await GetConnectionStringFromSecretAsync(
        secretsManager,
        builder.Configuration["AWS:SecretName"] ?? "Production/SecretsRotationDemo/RDS");

    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(connectionString));
}

var app = builder.Build();

// Apply migrations on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

app.MapOpenApi();
app.MapScalarApiReference();

app.MapGet("/", () => "Secrets Rotation Demo API - Visit /scalar/v1 for API docs");

app.MapGet("/products", async (AppDbContext db, CancellationToken ct) =>
    await db.Products.ToListAsync(ct));

app.MapGet("/products/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
    await db.Products.FindAsync([id], ct) is { } product
        ? Results.Ok(product)
        : Results.NotFound());

app.MapPost("/products", async (Product product, AppDbContext db, CancellationToken ct) =>
{
    db.Products.Add(product);
    await db.SaveChangesAsync(ct);
    return Results.Created($"/products/{product.Id}", product);
});

app.MapDelete("/products/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
{
    var product = await db.Products.FindAsync([id], ct);
    if (product is null)
    {
        return Results.NotFound();
    }

    db.Products.Remove(product);
    await db.SaveChangesAsync(ct);
    return Results.NoContent();
});

app.MapGet("/health/db", async (AppDbContext db, CancellationToken ct) =>
{
    try
    {
        await db.Database.CanConnectAsync(ct);
        return Results.Ok(new { Status = "Healthy", Timestamp = DateTime.UtcNow });
    }
    catch (Exception ex)
    {
        return Results.Problem($"Database connection failed: {ex.Message}");
    }
});

// Endpoint to force credential refresh (useful for testing rotation)
app.MapPost("/admin/refresh-credentials", async (ResilientDbContextFactory factory, CancellationToken ct) =>
{
    await factory.InvalidateCacheAsync(ct);
    return Results.Ok(new { Message = "Credentials cache invalidated and refreshed", Timestamp = DateTime.UtcNow });
});

app.Run();

static async Task<string> GetConnectionStringFromSecretAsync(IAmazonSecretsManager secretsManager, string secretName)
{
    var request = new GetSecretValueRequest
    {
        SecretId = secretName
    };

    var response = await secretsManager.GetSecretValueAsync(request);

    // Use JsonElement to handle mixed types (port is a number, others are strings)
    var secret = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(response.SecretString)!;

    // Use NpgsqlConnectionStringBuilder to properly escape special characters in password
    var builder = new NpgsqlConnectionStringBuilder
    {
        Host = secret["host"].ToString(),
        Port = secret["port"].GetInt32(),
        Database = secret["dbInstanceIdentifier"].ToString(),
        Username = secret["username"].ToString(),
        Password = secret["password"].ToString()
    };

    return builder.ConnectionString;
}

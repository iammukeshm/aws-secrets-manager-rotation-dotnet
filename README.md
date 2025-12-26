# AWS Secrets Manager Rotation with .NET

This sample demonstrates how to automatically rotate RDS database credentials using AWS Secrets Manager and consume them in an ASP.NET Core application with zero downtime.

## Article

This is the companion code for the article: [Automate RDS Credential Rotation with AWS Secrets Manager for .NET](https://codewithmukesh.com/blog/aws-secrets-manager-rotation-dotnet/)

## Prerequisites

- .NET 10 SDK
- Visual Studio 2026 or VS Code (Note: .NET 10 requires Visual Studio 2026)
- AWS Account with configured credentials
- AWS CLI installed and configured
- PostgreSQL (local for development, RDS for production)

## Project Structure

```
SecretsRotation.Api/
├── Data/
│   └── AppDbContext.cs          # EF Core DbContext
├── Models/
│   └── Product.cs               # Sample entity
├── Services/
│   └── ResilientDbContextFactory.cs  # Handles credential refresh
├── Program.cs                   # Application entry point
├── appsettings.json            # Configuration
└── appsettings.Development.json # Development configuration
```

## Getting Started

### Local Development

1. Start a local PostgreSQL instance (or use Docker):

```bash
docker run --name postgres-dev -e POSTGRES_PASSWORD=postgres -p 5432:5432 -d postgres:18
```

2. Run the application:

```bash
cd SecretsRotation.Api
dotnet run
```

3. Open `https://localhost:5001/scalar/v1` for API documentation.

### Production (with AWS)

1. Create an RDS PostgreSQL instance in AWS.

2. Store the credentials in Secrets Manager with the name `Production/SecretsRotationDemo/RDS`.

3. Enable automatic rotation in Secrets Manager.

4. Run the application with the Production environment:

```bash
ASPNETCORE_ENVIRONMENT=Production dotnet run
```

## API Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Health check |
| GET | `/products` | List all products |
| GET | `/products/{id}` | Get product by ID |
| POST | `/products` | Create a new product |
| DELETE | `/products/{id}` | Delete a product |
| GET | `/health/db` | Database health check |
| POST | `/admin/refresh-credentials` | Force credential cache refresh |

## Configuration

### appsettings.json

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=secretsrotation;Username=postgres;Password=postgres"
  },
  "AWS": {
    "SecretName": "Production/SecretsRotationDemo/RDS"
  }
}
```

## Key Features

- **Automatic credential rotation**: Works seamlessly with AWS Secrets Manager rotation.
- **Credential caching**: Minimizes API calls to Secrets Manager (5-minute cache).
- **Environment-aware**: Uses local connection string in development, Secrets Manager in production.
- **Health endpoints**: Monitor database connectivity.

## License

MIT

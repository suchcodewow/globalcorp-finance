using System.Text.Json.Serialization;
using Globalcorp.Finance.Api;
using Globalcorp.Finance.Domain;
using Globalcorp.Finance.Storage;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MySqlConnector;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    // Contract: camelCase (the default) and enums as UPPER_SNAKE strings.
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CustomerGenerator>();
builder.Services.AddSingleton<FinanceService>();

StorageMode storage = StorageSettings.Mode(builder.Configuration);
if (storage == StorageMode.Db)
{
    builder.Services.AddSingleton(_ => StorageSettings.CreateDataSource(StorageSettings.ConnectionString(builder.Configuration)));
    builder.Services.AddSingleton<IFinanceRepository, MySqlFinanceRepository>();
}
else
{
    builder.Services.AddSingleton<IFinanceRepository, InMemoryFinanceRepository>();
}
builder.Services.AddHealthChecks().AddCheck<StorageHealthCheck>("storage", tags: ["ready"]);

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.MapGet("/", () => new { service = "globalcorp-finance", storage = storage.ToString().ToLowerInvariant() });
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.MapFinanceApi();

app.Logger.LogInformation("globalcorp-finance starting with {Storage} storage", storage);
app.Run();

/// <summary>Exposed for WebApplicationFactory in tests.</summary>
public partial class Program;

public enum StorageMode { Memory, Db }

/// <summary>
/// Storage configuration from environment variables:
/// <c>STORAGE_MODE=memory|db</c>, and for db either <c>FINANCE_DB_CONNECTION</c> (a full MySQL
/// connection string) or the parts <c>MYSQL_HOST</c>, <c>MYSQL_PORT</c>, <c>MYSQL_DATABASE</c>,
/// <c>MYSQL_USER</c>, <c>MYSQL_PASSWORD</c> (convenient with Kubernetes secrets).
/// </summary>
public static class StorageSettings
{
    public static StorageMode Mode(IConfiguration config) =>
        (config["STORAGE_MODE"] ?? "memory").Trim().ToLowerInvariant() switch
        {
            "memory" => StorageMode.Memory,
            "db" or "mysql" => StorageMode.Db,
            var other => throw new InvalidOperationException($"Unknown STORAGE_MODE '{other}'. Use 'memory' or 'db'."),
        };

    public static string ConnectionString(IConfiguration config)
    {
        if (config["FINANCE_DB_CONNECTION"] is { Length: > 0 } full)
        {
            return full;
        }
        var csb = new MySqlConnectionStringBuilder
        {
            Server = config["MYSQL_HOST"] ?? "localhost",
            Port = uint.TryParse(config["MYSQL_PORT"], out uint port) ? port : 3306,
            Database = config["MYSQL_DATABASE"] ?? "finance",
            UserID = config["MYSQL_USER"] ?? "finance",
            Password = config["MYSQL_PASSWORD"] ?? "",
            CharacterSet = "utf8mb4",
            ConnectionTimeout = 5,
        };
        return csb.ConnectionString;
    }

    /// <summary>
    /// Creates the MySQL data source with settings the repository depends on, even when the
    /// connection string came from outside: ids are CHAR(36) strings, not Guids.
    /// </summary>
    public static MySqlDataSource CreateDataSource(string connectionString)
    {
        var csb = new MySqlConnectionStringBuilder(connectionString) { GuidFormat = MySqlGuidFormat.None };
        return new MySqlDataSource(csb.ConnectionString);
    }
}

internal sealed class StorageHealthCheck(IFinanceRepository repository) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await repository.IsReadyAsync(ct)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database unreachable or schema not applied (run the Liquibase changelog).");
}

using MySqlConnector;
using Testcontainers.MySql;

namespace Globalcorp.Finance.Tests;

/// <summary>
/// One MySQL 8.4 container for the whole run, with the real Liquibase changelog SQL applied.
/// Requires Docker. Run with: dotnet test tests/Finance.IntegrationTests
/// </summary>
[SetUpFixture]
public sealed class MySqlFixture
{
    private static MySqlContainer? _container;

    public static string ConnectionString { get; private set; } = "";

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        _container = new MySqlBuilder("mysql:8.4")
            .WithDatabase("finance")
            .WithUsername("finance")
            .WithPassword("finance-test")
            .Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        // Apply every changeset in changelog order. Liquibase directives ("--changeset", "--rollback")
        // have no space after "--", which MySQL does not treat as a comment, so drop those lines.
        string changes = Path.Combine(TestContext.CurrentContext.TestDirectory, "db", "changelog", "changes");
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync();
        foreach (string file in Directory.GetFiles(changes, "*.sql").Order(StringComparer.Ordinal))
        {
            IEnumerable<string> sql = (await File.ReadAllLinesAsync(file)).Where(l => !l.TrimStart().StartsWith("--"));
            await using var cmd = new MySqlCommand(string.Join('\n', sql), conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public static MySqlDataSource NewDataSource() => StorageSettings.CreateDataSource(ConnectionString);
}

using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace Globalcorp.Finance.Tests;

public class StorageSettingsTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Test]
    public void DefaultsToMemory() => Assert.That(StorageSettings.Mode(Config()), Is.EqualTo(StorageMode.Memory));

    [TestCase("db"), TestCase("DB"), TestCase("mysql")]
    public void DbModeAliases(string value) =>
        Assert.That(StorageSettings.Mode(Config(("STORAGE_MODE", value))), Is.EqualTo(StorageMode.Db));

    [Test]
    public void UnknownModeFailsFast() =>
        Assert.Throws<InvalidOperationException>(() => StorageSettings.Mode(Config(("STORAGE_MODE", "oracle"))));

    [Test]
    public void FullConnectionStringWins()
    {
        var cs = StorageSettings.ConnectionString(Config(("FINANCE_DB_CONNECTION", "Server=x;Database=y"), ("MYSQL_HOST", "ignored")));
        Assert.That(cs, Is.EqualTo("Server=x;Database=y"));
    }

    [Test]
    public void BuildsConnectionStringFromParts()
    {
        var csb = new MySqlConnectionStringBuilder(StorageSettings.ConnectionString(Config(
            ("MYSQL_HOST", "mysql.globalcorp"), ("MYSQL_PORT", "3307"), ("MYSQL_DATABASE", "fin"),
            ("MYSQL_USER", "svc"), ("MYSQL_PASSWORD", "s3cret"))));

        Assert.That(csb.Server, Is.EqualTo("mysql.globalcorp"));
        Assert.That(csb.Port, Is.EqualTo(3307));
        Assert.That(csb.Database, Is.EqualTo("fin"));
        Assert.That(csb.UserID, Is.EqualTo("svc"));
        Assert.That(csb.Password, Is.EqualTo("s3cret"));
        Assert.That(csb.CharacterSet, Is.EqualTo("utf8mb4"));
    }
}

public class DataSourceTests
{
    [Test]
    public void DataSourceAlwaysDisablesGuidConversion()
    {
        using var ds = StorageSettings.CreateDataSource("Server=x;Database=y;GuidFormat=Char36");
        var csb = new MySqlConnector.MySqlConnectionStringBuilder(ds.ConnectionString);
        Assert.That(csb.GuidFormat, Is.EqualTo(MySqlConnector.MySqlGuidFormat.None));
    }
}

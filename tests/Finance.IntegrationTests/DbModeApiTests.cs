using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Globalcorp.Finance.Tests;

/// <summary>The full service in STORAGE_MODE=db against the container.</summary>
public class DbModeApiTests
{
    [Test]
    public async Task ServesTheContractFromMySql()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("STORAGE_MODE", "db");
            b.UseSetting("FINANCE_DB_CONNECTION", MySqlFixture.ConnectionString);
        });
        using var http = factory.CreateClient();

        var info = await http.GetFromJsonAsync<JsonElement>("/");
        Assert.That(info.GetProperty("storage").GetString(), Is.EqualTo("db"));
        Assert.That((await http.GetAsync("/health/ready")).StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var accounts = await http.GetFromJsonAsync<JsonElement>("/api/v1/users/db-api-user/accounts");
        Assert.That(accounts[0].GetProperty("type").GetString(), Is.EqualTo("CHECKING"));

        var transfer = await http.PostAsJsonAsync("/api/v1/users/db-api-user/transfers", new
        {
            fromAccountId = accounts[0].GetProperty("id").GetString(),
            toAccountId = accounts[1].GetProperty("id").GetString(),
            amount = 5m,
        });
        var result = await transfer.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(result.GetProperty("success").GetBoolean(), Is.True, result.GetRawText());
    }
}

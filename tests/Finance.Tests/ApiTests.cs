using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Globalcorp.Finance.Tests;

/// <summary>End-to-end HTTP tests in memory mode. JSON assertions pin the contract the UI relies on.</summary>
public class ApiTests
{
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _http = null!;

    [OneTimeSetUp]
    public void Start()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("STORAGE_MODE", "memory");
            b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FixedTimeProvider())));
        });
        _http = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public void Stop()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    private async Task<JsonElement> GetJson(string url)
    {
        var response = await _http.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), url);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Test]
    public async Task AccountsUseContractFieldNamesAndEnumStrings()
    {
        var accounts = await GetJson("/api/v1/users/api-user/accounts");
        var first = accounts[0];

        Assert.That(first.GetProperty("type").GetString(), Is.EqualTo("CHECKING"));
        Assert.That(first.GetProperty("name").GetString(), Is.EqualTo("Everyday Checking"));
        Assert.That(first.GetProperty("maskedNumber").GetString(), Does.StartWith("•••• "));
        Assert.That(first.GetProperty("balance").ValueKind, Is.EqualTo(JsonValueKind.Number));
        Assert.That(first.GetProperty("currency").GetString(), Is.EqualTo("USD"));
        Assert.That(first.TryGetProperty("transferable", out _), Is.False, "computed properties must not leak into the contract");
    }

    [Test]
    public async Task TransactionsUseIsoDatesAndHonorLimitAndAccountFilter()
    {
        var accounts = await GetJson("/api/v1/users/api-user/accounts");
        string checkingId = accounts[0].GetProperty("id").GetString()!;

        var txs = await GetJson($"/api/v1/users/api-user/transactions?limit=3&accountId={checkingId}");

        Assert.That(txs.GetArrayLength(), Is.EqualTo(3));
        foreach (var t in txs.EnumerateArray())
        {
            Assert.That(t.GetProperty("date").GetString(), Does.Match(@"^\d{4}-\d{2}-\d{2}$"));
            Assert.That(t.GetProperty("accountId").GetString(), Is.EqualTo(checkingId));
        }
    }

    [Test]
    public async Task DefaultLimitIs25()
    {
        var txs = await GetJson("/api/v1/users/limit-user/transactions");
        Assert.That(txs.GetArrayLength(), Is.EqualTo(25));
    }

    [Test]
    public async Task TransferRoundTrip()
    {
        var accounts = await GetJson("/api/v1/users/transfer-user/accounts");
        var body = new
        {
            fromAccountId = accounts[0].GetProperty("id").GetString(),
            toAccountId = accounts[1].GetProperty("id").GetString(),
            amount = 12.34m,
            memo = "API test",
        };

        var response = await _http.PostAsJsonAsync("/api/v1/users/transfer-user/transfers", body);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(result.GetProperty("success").GetBoolean(), Is.True);
        Assert.That(result.GetProperty("confirmationId").GetString(), Does.StartWith("TRF-"));
        var latest = await GetJson("/api/v1/users/transfer-user/transactions?limit=1");
        Assert.That(latest[0].GetProperty("description").GetString(), Is.EqualTo("API test from Everyday Checking"));
    }

    [Test]
    public async Task BusinessFailuresReturn200WithSuccessFalse()
    {
        var response = await _http.PostAsJsonAsync("/api/v1/users/transfer-user/transfers",
            new { fromAccountId = "x", toAccountId = "y", amount = 0 });
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(result.GetProperty("success").GetBoolean(), Is.False);
        Assert.That(result.GetProperty("message").GetString(), Is.EqualTo("Enter an amount greater than zero."));
    }

    [Test]
    public async Task UsernamesAreCaseInsensitive()
    {
        var upper = await GetJson("/api/v1/users/CaseUser/accounts");
        var lower = await GetJson("/api/v1/users/caseuser/accounts");
        Assert.That(upper.GetRawText(), Is.EqualTo(lower.GetRawText()));
    }

    [TestCase("bad%20name")]
    [TestCase("semi;colon")]
    public async Task InvalidUsernamesAreRejected(string username)
    {
        var response = await _http.GetAsync($"/api/v1/users/{username}/accounts");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task HealthEndpointsAreUp()
    {
        Assert.That((await _http.GetAsync("/health/live")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await _http.GetAsync("/health/ready")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var info = await GetJson("/");
        Assert.That(info.GetProperty("storage").GetString(), Is.EqualTo("memory"));
    }
}

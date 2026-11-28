using Globalcorp.Finance.Domain;
using Globalcorp.Finance.Storage;

namespace Globalcorp.Finance.Tests;

public class FinanceServiceTests
{
    private FinanceService _service = null!;

    [SetUp]
    public void SetUp() =>
        _service = new FinanceService(new InMemoryFinanceRepository(), new CustomerGenerator(new FixedTimeProvider()));

    private async Task<(Account Checking, Account Savings)> CheckingAndSavings(string user = "jdoe")
    {
        var accounts = await _service.GetAccountsAsync(user);
        return (accounts.Single(a => a.Type == AccountType.CHECKING), accounts.Single(a => a.Type == AccountType.SAVINGS));
    }

    [Test]
    public async Task TransferMovesMoneyRoundsToCentsAndRecordsBothSides()
    {
        var (checking, savings) = await CheckingAndSavings();

        var result = await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, savings.Id, 25.505m, "Rent"));

        Assert.That(result.Success, Is.True, result.Message);
        Assert.That(result.Message, Is.EqualTo("Transferred $25.51 to High-Yield Savings."));
        Assert.That(result.ConfirmationId, Does.Match("^TRF-[0-9A-F]{8}$"));

        var (checkingAfter, savingsAfter) = await CheckingAndSavings();
        Assert.That(checkingAfter.Balance, Is.EqualTo(checking.Balance - 25.51m));
        Assert.That(savingsAfter.Balance, Is.EqualTo(savings.Balance + 25.51m));

        var latest = await _service.GetTransactionsAsync("jdoe", null, 2);
        Assert.That(latest.Select(t => t.Description),
            Is.EqualTo(new[] { "Rent from Everyday Checking", "Rent to High-Yield Savings" }));
    }

    [Test]
    public async Task BlankMemoBecomesOnlineTransfer()
    {
        var (checking, savings) = await CheckingAndSavings();
        await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, savings.Id, 1m, "  "));
        var latest = await _service.GetTransactionsAsync("jdoe", checking.Id, 1);
        Assert.That(latest[0].Description, Is.EqualTo("Online transfer to High-Yield Savings"));
    }

    [TestCase(null), TestCase(0), TestCase(-5)]
    public async Task RejectsNonPositiveAmounts(int? amount)
    {
        var (checking, savings) = await CheckingAndSavings();
        var result = await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, savings.Id, amount, null));
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Is.EqualTo("Enter an amount greater than zero."));
    }

    [Test]
    public async Task RejectsSameAccount()
    {
        var (checking, _) = await CheckingAndSavings();
        var result = await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, checking.Id, 10m, null));
        Assert.That(result.Message, Is.EqualTo("Choose two different accounts."));
    }

    [Test]
    public async Task RejectsInsufficientFundsWithoutChangingBalances()
    {
        var (checking, savings) = await CheckingAndSavings();
        var result = await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, savings.Id, checking.Balance + 1, null));

        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Is.EqualTo("Insufficient funds in Everyday Checking."));
        Assert.That((await CheckingAndSavings()).Checking.Balance, Is.EqualTo(checking.Balance));
    }

    [Test]
    public async Task RejectsUnknownAccountsAndOtherCustomersAccounts()
    {
        var (aliceChecking, _) = await CheckingAndSavings("alice");
        var (_, savings) = await CheckingAndSavings();

        Assert.That((await _service.TransferAsync("jdoe", new TransferRequest("nope", savings.Id, 1m, null))).Message,
            Is.EqualTo("Account not found."));
        Assert.That((await _service.TransferAsync("jdoe", new TransferRequest(aliceChecking.Id, savings.Id, 1m, null))).Message,
            Is.EqualTo("Account not found."));
    }

    [Test]
    public async Task RejectsCreditCardAndBrokerageTransfers()
    {
        // Find a generated customer that has a non-transferable account.
        for (int i = 0; i < 50; i++)
        {
            string user = "user" + i;
            var accounts = await _service.GetAccountsAsync(user);
            var other = accounts.FirstOrDefault(a => !a.Transferable);
            if (other is null)
            {
                continue;
            }
            var result = await _service.TransferAsync(user, new TransferRequest(accounts[0].Id, other.Id, 1m, null));
            Assert.That(result.Message, Is.EqualTo("Transfers are only available between checking and savings."));
            return;
        }
        Assert.Fail("No generated customer had a credit card or brokerage account.");
    }

    [Test]
    public async Task TransactionsAreNewestFirstAndRespectLimitAndFilter()
    {
        var all = await _service.GetTransactionsAsync("jdoe", null, 500);
        Assert.That(all, Has.Count.LessThanOrEqualTo(FinanceService.MaxTransactions));
        Assert.That(all.Select(t => t.Date), Is.Ordered.Descending);

        Assert.That(await _service.GetTransactionsAsync("jdoe", null, 5), Has.Count.EqualTo(5));
        var (checking, _) = await CheckingAndSavings();
        Assert.That(await _service.GetTransactionsAsync("jdoe", checking.Id, 50),
            Has.All.Matches<Transaction>(t => t.AccountId == checking.Id));
    }

    [Test]
    public async Task ExistingCustomerKeepsTheirData()
    {
        var (checking, savings) = await CheckingAndSavings();
        await _service.TransferAsync("jdoe", new TransferRequest(checking.Id, savings.Id, 10m, null));

        // A later request must not regenerate (which would undo the transfer).
        Assert.That((await CheckingAndSavings()).Checking.Balance, Is.EqualTo(checking.Balance - 10m));
    }

    [TestCase("JDoe", "jdoe")]
    [TestCase("  a.b_c@d-e ", "a.b_c@d-e")]
    [TestCase("bad name", null)]
    [TestCase("", null)]
    [TestCase("semi;colon", null)]
    public void NormalizesUsernames(string raw, string? expected)
    {
        Assert.That(FinanceService.NormalizeUsername(raw), Is.EqualTo(expected));
    }

    [Test]
    public void RejectsOverlongUsernames()
    {
        Assert.That(FinanceService.NormalizeUsername(new string('a', 65)), Is.Null);
    }
}

public class DollarsTests
{
    [TestCase("0", "$0.00")]
    [TestCase("25.5", "$25.50")]
    [TestCase("1234567.891", "$1,234,567.89")]
    [TestCase("-45.1", "-$45.10")]
    public void FormatsUsDollarsWithoutCultureData(string amount, string expected) =>
        Assert.That(Globalcorp.Finance.Domain.FinanceService.Dollars(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)),
            Is.EqualTo(expected));
}

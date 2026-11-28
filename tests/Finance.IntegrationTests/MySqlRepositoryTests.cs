using Globalcorp.Finance.Domain;
using Globalcorp.Finance.Storage;
using MySqlConnector;

namespace Globalcorp.Finance.Tests;

public class MySqlRepositoryTests
{
    private MySqlDataSource _dataSource = null!;
    private MySqlFinanceRepository _repo = null!;
    private readonly CustomerGenerator _generator = new(new FixedTimeProvider());

    [SetUp]
    public void SetUp()
    {
        _dataSource = MySqlFixture.NewDataSource();
        _repo = new MySqlFinanceRepository(_dataSource);
    }

    [TearDown]
    public void TearDown() => _dataSource.Dispose();

    private static string NewUser() => "it-" + Guid.NewGuid().ToString("N")[..12];

    [Test]
    public async Task StoresExactlyWhatTheGeneratorProduces()
    {
        string user = NewUser();
        await _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None);
        var expected = _generator.Generate(user);

        var accounts = await _repo.GetAccountsAsync(user, CancellationToken.None);
        Assert.That(accounts, Is.EqualTo(expected.Accounts), "masked numbers need utf8mb4; balances need DECIMAL(15,2)");

        var txs = await _repo.GetTransactionsAsync(user, null, 500, CancellationToken.None);
        Assert.That(txs, Is.EquivalentTo(expected.Transactions));
    }

    [Test]
    public async Task OrderingMatchesTheInMemoryStore()
    {
        string user = NewUser();
        var memory = new InMemoryFinanceRepository();
        await memory.EnsureCustomerAsync(user, _generator, CancellationToken.None);
        await _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None);

        var fromMySql = await _repo.GetTransactionsAsync(user, null, 30, CancellationToken.None);
        var fromMemory = await memory.GetTransactionsAsync(user, null, 30, CancellationToken.None);
        Assert.That(fromMySql, Is.EqualTo(fromMemory));
    }

    [Test]
    public async Task ConcurrentFirstRequestsCreateTheCustomerOnce()
    {
        string user = NewUser();
        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None)));

        var accounts = await _repo.GetAccountsAsync(user, CancellationToken.None);
        Assert.That(accounts, Has.Count.EqualTo(_generator.Generate(user).Accounts.Count));
    }

    [Test]
    public async Task TransferIsAtomicAndPersisted()
    {
        string user = NewUser();
        await _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None);
        var accounts = await _repo.GetAccountsAsync(user, CancellationToken.None);
        var (checking, savings) = (accounts[0], accounts[1]);

        var outcome = await _repo.TransferAsync(user,
            new TransferCommand(checking.Id, savings.Id, 10.25m, "Rent", _generator.Today, "TRF-IT"), CancellationToken.None);

        Assert.That(outcome.Status, Is.EqualTo(TransferStatus.Completed));
        var after = await _repo.GetAccountsAsync(user, CancellationToken.None);
        Assert.That(after[0].Balance, Is.EqualTo(checking.Balance - 10.25m));
        Assert.That(after[1].Balance, Is.EqualTo(savings.Balance + 10.25m));
        var latest = await _repo.GetTransactionsAsync(user, null, 2, CancellationToken.None);
        Assert.That(latest.Select(t => t.Description), Is.EqualTo(new[] { "Rent from Everyday Checking", "Rent to High-Yield Savings" }));
    }

    [Test]
    public async Task ConcurrentTransfersNeverOverdraw()
    {
        string user = NewUser();
        await _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None);
        var accounts = await _repo.GetAccountsAsync(user, CancellationToken.None);
        var (checking, savings) = (accounts[0], accounts[1]);
        decimal slice = Math.Floor(checking.Balance / 3 * 100) / 100;

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => _repo.TransferAsync(user,
            new TransferCommand(checking.Id, savings.Id, slice, "t", _generator.Today, "TRF-" + i), CancellationToken.None)));

        Assert.That(outcomes.Count(o => o.Status == TransferStatus.Completed), Is.EqualTo(3));
        var after = await _repo.GetAccountsAsync(user, CancellationToken.None);
        Assert.That(after[0].Balance, Is.EqualTo(checking.Balance - 3 * slice));
    }

    [Test]
    public async Task OppositeTransfersDoNotDeadlock()
    {
        string user = NewUser();
        await _repo.EnsureCustomerAsync(user, _generator, CancellationToken.None);
        var accounts = await _repo.GetAccountsAsync(user, CancellationToken.None);
        var (a, b) = (accounts[0], accounts[1]);

        var work = Enumerable.Range(0, 20).Select(i => i % 2 == 0
            ? _repo.TransferAsync(user, new TransferCommand(a.Id, b.Id, 1m, "ab", _generator.Today, "TRF-A" + i), CancellationToken.None)
            : _repo.TransferAsync(user, new TransferCommand(b.Id, a.Id, 1m, "ba", _generator.Today, "TRF-B" + i), CancellationToken.None));
        var outcomes = await Task.WhenAll(work);

        Assert.That(outcomes, Has.All.Matches<TransferOutcome>(o => o.Status == TransferStatus.Completed));
        var after = await _repo.GetAccountsAsync(user, CancellationToken.None);
        Assert.That(after[0].Balance + after[1].Balance, Is.EqualTo(a.Balance + b.Balance));
    }

    [Test]
    public async Task CannotTouchAnotherCustomersAccounts()
    {
        string owner = NewUser(), intruder = NewUser();
        await _repo.EnsureCustomerAsync(owner, _generator, CancellationToken.None);
        await _repo.EnsureCustomerAsync(intruder, _generator, CancellationToken.None);
        var victim = (await _repo.GetAccountsAsync(owner, CancellationToken.None))[0];
        var mine = (await _repo.GetAccountsAsync(intruder, CancellationToken.None))[1];

        var outcome = await _repo.TransferAsync(intruder,
            new TransferCommand(victim.Id, mine.Id, 1m, "x", _generator.Today, "TRF-X"), CancellationToken.None);

        Assert.That(outcome.Status, Is.EqualTo(TransferStatus.AccountNotFound));
    }

    [Test]
    public async Task ReadyWhenSchemaIsApplied() =>
        Assert.That(await _repo.IsReadyAsync(CancellationToken.None), Is.True);

    [Test]
    public async Task NotReadyWhenDatabaseIsUnreachable()
    {
        await using var bad = new MySqlDataSource("Server=127.0.0.1;Port=1;User ID=x;Password=y;Connection Timeout=1");
        Assert.That(await new MySqlFinanceRepository(bad).IsReadyAsync(CancellationToken.None), Is.False);
    }
}

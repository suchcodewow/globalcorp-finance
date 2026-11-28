using Globalcorp.Finance.Domain;
using Globalcorp.Finance.Storage;

namespace Globalcorp.Finance.Tests;

public class InMemoryRepositoryTests
{
    [Test]
    public async Task ConcurrentEnsuresNeverRegenerateAnExistingCustomer()
    {
        var repo = new InMemoryFinanceRepository();
        var generator = new CustomerGenerator(new FixedTimeProvider());

        // Many simultaneous first requests...
        await Task.WhenAll(Enumerable.Range(0, 32).Select(_ =>
            Task.Run(() => repo.EnsureCustomerAsync("racer", generator, CancellationToken.None))));
        var accounts = await repo.GetAccountsAsync("racer", CancellationToken.None);
        var checking = accounts.Single(a => a.Type == AccountType.CHECKING);
        var savings = accounts.Single(a => a.Type == AccountType.SAVINGS);
        await repo.TransferAsync("racer", new TransferCommand(checking.Id, savings.Id, 1m, "t", generator.Today, "TRF-1"),
            CancellationToken.None);

        // ...and more ensures afterwards must keep the transfer, not regenerate the customer.
        await Task.WhenAll(Enumerable.Range(0, 32).Select(_ =>
            Task.Run(() => repo.EnsureCustomerAsync("racer", generator, CancellationToken.None))));
        var after = (await repo.GetAccountsAsync("racer", CancellationToken.None)).Single(a => a.Id == checking.Id);
        Assert.That(after.Balance, Is.EqualTo(checking.Balance - 1m));
    }

    [Test]
    public void ReadingAnUnknownCustomerIsAProgrammingError()
    {
        var repo = new InMemoryFinanceRepository();
        Assert.ThrowsAsync<InvalidOperationException>(() => repo.GetAccountsAsync("ghost", CancellationToken.None));
    }

    [Test]
    public async Task ConcurrentTransfersNeverOverdraw()
    {
        var repo = new InMemoryFinanceRepository();
        var generator = new CustomerGenerator(new FixedTimeProvider());
        await repo.EnsureCustomerAsync("busy", generator, CancellationToken.None);
        var accounts = await repo.GetAccountsAsync("busy", CancellationToken.None);
        var checking = accounts.Single(a => a.Type == AccountType.CHECKING);
        var savings = accounts.Single(a => a.Type == AccountType.SAVINGS);

        // Each transfer moves a third of the starting balance; only three can succeed.
        decimal slice = Math.Floor(checking.Balance / 3 * 100) / 100;
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() =>
            repo.TransferAsync("busy", new TransferCommand(checking.Id, savings.Id, slice, "t", generator.Today, "TRF-" + i),
                CancellationToken.None))));

        Assert.That(outcomes.Count(o => o.Status == TransferStatus.Completed), Is.EqualTo(3));
        var after = (await repo.GetAccountsAsync("busy", CancellationToken.None)).Single(a => a.Id == checking.Id);
        Assert.That(after.Balance, Is.GreaterThanOrEqualTo(0));
        Assert.That(after.Balance, Is.EqualTo(checking.Balance - 3 * slice));
    }
}

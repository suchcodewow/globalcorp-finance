using System.Collections.Concurrent;
using Globalcorp.Finance.Domain;

namespace Globalcorp.Finance.Storage;

/// <summary>Process-local storage. Data is lost on restart, but regenerated identically from the username.</summary>
public sealed class InMemoryFinanceRepository : IFinanceRepository
{
    private readonly ConcurrentDictionary<string, Lazy<Ledger>> _ledgers = new();

    public Task EnsureCustomerAsync(string username, CustomerGenerator generator, CancellationToken ct)
    {
        // Lazy guarantees one generation per user even under concurrent first requests.
        _ = _ledgers.GetOrAdd(username, u => new Lazy<Ledger>(() => new Ledger(generator.Generate(u)))).Value;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Account>> GetAccountsAsync(string username, CancellationToken ct)
    {
        Ledger ledger = Get(username);
        lock (ledger)
        {
            return Task.FromResult<IReadOnlyList<Account>>([.. ledger.Accounts]);
        }
    }

    public Task<IReadOnlyList<Transaction>> GetTransactionsAsync(string username, string? accountId, int limit, CancellationToken ct)
    {
        Ledger ledger = Get(username);
        lock (ledger)
        {
            // Reverse insertion order, then a stable sort by date: same date => most recent entry first.
            IReadOnlyList<Transaction> result = ledger.Transactions
                .AsEnumerable()
                .Reverse()
                .Where(t => accountId is null || t.AccountId == accountId)
                .OrderByDescending(t => t.Date)
                .Take(limit)
                .ToList();
            return Task.FromResult(result);
        }
    }

    public Task<TransferOutcome> TransferAsync(string username, TransferCommand c, CancellationToken ct)
    {
        Ledger ledger = Get(username);
        lock (ledger)
        {
            int fromIdx = ledger.Accounts.FindIndex(a => a.Id == c.FromAccountId);
            int toIdx = ledger.Accounts.FindIndex(a => a.Id == c.ToAccountId);
            Account? source = fromIdx >= 0 ? ledger.Accounts[fromIdx] : null;
            Account? target = toIdx >= 0 ? ledger.Accounts[toIdx] : null;

            TransferStatus status = TransferRules.Check(source, target, c.Amount);
            if (status != TransferStatus.Completed)
            {
                return Task.FromResult(new TransferOutcome(status, source, target));
            }

            ledger.Accounts[fromIdx] = source! with { Balance = source.Balance - c.Amount };
            ledger.Accounts[toIdx] = target! with { Balance = target.Balance + c.Amount };
            var (debit, credit) = TransferRules.Entries(source, target, c);
            ledger.Transactions.Add(debit);
            ledger.Transactions.Add(credit);
            return Task.FromResult(new TransferOutcome(status, ledger.Accounts[fromIdx], ledger.Accounts[toIdx]));
        }
    }

    public Task<bool> IsReadyAsync(CancellationToken ct) => Task.FromResult(true);

    private Ledger Get(string username) =>
        _ledgers.TryGetValue(username, out var ledger)
            ? ledger.Value
            : throw new InvalidOperationException($"Customer '{username}' has not been ensured.");

    private sealed class Ledger(GeneratedCustomer generated)
    {
        public List<Account> Accounts { get; } = [.. generated.Accounts];
        public List<Transaction> Transactions { get; } = [.. generated.Transactions];
    }
}

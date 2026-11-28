using Globalcorp.Finance.Domain;

namespace Globalcorp.Finance.Storage;

/// <summary>
/// Storage for finance data. Two implementations, chosen by <c>STORAGE_MODE</c>:
/// <see cref="InMemoryFinanceRepository"/> (default) and <see cref="MySqlFinanceRepository"/>.
/// </summary>
public interface IFinanceRepository
{
    /// <summary>
    /// "Get or create": if the username has never been seen, generate and store its customer.
    /// Must be safe when two first requests for the same user arrive at once.
    /// </summary>
    Task EnsureCustomerAsync(string username, CustomerGenerator generator, CancellationToken ct);

    Task<IReadOnlyList<Account>> GetAccountsAsync(string username, CancellationToken ct);

    /// <summary>Newest first: latest date, then most recently recorded.</summary>
    Task<IReadOnlyList<Transaction>> GetTransactionsAsync(string username, string? accountId, int limit, CancellationToken ct);

    /// <summary>Atomically checks and applies a transfer, recording both ledger entries.</summary>
    Task<TransferOutcome> TransferAsync(string username, TransferCommand command, CancellationToken ct);

    /// <summary>For readiness probes: can the store serve requests?</summary>
    Task<bool> IsReadyAsync(CancellationToken ct);
}

public sealed record TransferCommand(
    string FromAccountId, string ToAccountId, decimal Amount, string Memo, DateOnly Date, string ConfirmationId);

public enum TransferStatus { Completed, AccountNotFound, NotTransferable, InsufficientFunds }

public sealed record TransferOutcome(TransferStatus Status, Account? From = null, Account? To = null);

/// <summary>Shared transfer rules, so both stores decide outcomes identically.</summary>
internal static class TransferRules
{
    public static TransferStatus Check(Account? from, Account? to, decimal amount)
    {
        if (from is null || to is null)
        {
            return TransferStatus.AccountNotFound;
        }
        if (!from.Transferable || !to.Transferable)
        {
            return TransferStatus.NotTransferable;
        }
        return from.Balance < amount ? TransferStatus.InsufficientFunds : TransferStatus.Completed;
    }

    public static (Transaction Debit, Transaction Credit) Entries(Account from, Account to, TransferCommand c) =>
        (new Transaction(Guid.NewGuid().ToString(), from.Id, c.Date, $"{c.Memo} to {to.Name}", "Transfer", -c.Amount),
         new Transaction(Guid.NewGuid().ToString(), to.Id, c.Date, $"{c.Memo} from {from.Name}", "Transfer", c.Amount));
}

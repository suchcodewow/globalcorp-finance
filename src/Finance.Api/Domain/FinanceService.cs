using System.Globalization;
using System.Text.RegularExpressions;
using Globalcorp.Finance.Storage;

namespace Globalcorp.Finance.Domain;

/// <summary>Business rules. Storage-agnostic: the same rules apply in memory and MySQL modes.</summary>
public sealed partial class FinanceService(IFinanceRepository repository, CustomerGenerator generator)
{
    public const int MaxTransactions = 200;

    [GeneratedRegex("^[a-z0-9._@-]{1,64}$")]
    private static partial Regex UsernamePattern();

    /// <summary>Lower-cases and validates a username from the URL. Returns null if invalid.</summary>
    public static string? NormalizeUsername(string? raw)
    {
        string normalized = (raw ?? string.Empty).Trim().ToLowerInvariant();
        return UsernamePattern().IsMatch(normalized) ? normalized : null;
    }

    public async Task<IReadOnlyList<Account>> GetAccountsAsync(string username, CancellationToken ct = default)
    {
        await repository.EnsureCustomerAsync(username, generator, ct);
        return await repository.GetAccountsAsync(username, ct);
    }

    public async Task<IReadOnlyList<Transaction>> GetTransactionsAsync(
        string username, string? accountId, int limit, CancellationToken ct = default)
    {
        await repository.EnsureCustomerAsync(username, generator, ct);
        return await repository.GetTransactionsAsync(username, string.IsNullOrWhiteSpace(accountId) ? null : accountId,
            Math.Clamp(limit, 1, MaxTransactions), ct);
    }

    public async Task<TransferResult> TransferAsync(string username, TransferRequest request, CancellationToken ct = default)
    {
        if (request.Amount is not { } requested || requested <= 0)
        {
            return TransferResult.Fail("Enter an amount greater than zero.");
        }
        if (string.IsNullOrWhiteSpace(request.FromAccountId) || request.FromAccountId == request.ToAccountId)
        {
            return TransferResult.Fail("Choose two different accounts.");
        }
        if (string.IsNullOrWhiteSpace(request.ToAccountId))
        {
            return TransferResult.Fail("Account not found.");
        }

        decimal amount = Math.Round(requested, 2, MidpointRounding.AwayFromZero);
        string memo = string.IsNullOrWhiteSpace(request.Memo) ? "Online transfer" : request.Memo.Trim();
        if (memo.Length > 60)
        {
            memo = memo[..60];
        }

        await repository.EnsureCustomerAsync(username, generator, ct);
        var command = new TransferCommand(request.FromAccountId, request.ToAccountId, amount, memo, generator.Today,
            "TRF-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());
        TransferOutcome outcome = await repository.TransferAsync(username, command, ct);

        return outcome.Status switch
        {
            TransferStatus.Completed => new TransferResult(true,
                $"Transferred {Dollars(amount)} to {outcome.To!.Name}.",
                command.ConfirmationId),
            TransferStatus.NotTransferable => TransferResult.Fail("Transfers are only available between checking and savings."),
            TransferStatus.InsufficientFunds => TransferResult.Fail($"Insufficient funds in {outcome.From!.Name}."),
            _ => TransferResult.Fail("Account not found."),
        };
    }

    /// <summary>"$1,234.50". Explicit, because the service runs with invariant globalization.</summary>
    internal static string Dollars(decimal amount) =>
        (amount < 0 ? "-$" : "$") + Math.Abs(amount).ToString("#,##0.00", CultureInfo.InvariantCulture);
}

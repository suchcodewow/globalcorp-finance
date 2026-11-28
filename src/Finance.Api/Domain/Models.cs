using System.Text.Json.Serialization;

namespace Globalcorp.Finance.Domain;

/// <summary>Account kinds. Serialized as UPPER_SNAKE strings per the Globalcorp API contract.</summary>
public enum AccountType
{
    CHECKING,
    SAVINGS,
    CREDIT_CARD,
    BROKERAGE,
}

public sealed record Account(
    string Id,
    AccountType Type,
    string Name,
    string MaskedNumber,
    decimal Balance,
    string Currency)
{
    /// <summary>Only checking and savings accounts can send or receive transfers. Not part of the API contract.</summary>
    [JsonIgnore]
    public bool Transferable => Type is AccountType.CHECKING or AccountType.SAVINGS;
}

/// <summary>A ledger entry. Negative amounts are money out.</summary>
public sealed record Transaction(
    string Id,
    string AccountId,
    DateOnly Date,
    string Description,
    string Category,
    decimal Amount);

public sealed record TransferRequest(string? FromAccountId, string? ToAccountId, decimal? Amount, string? Memo);

public sealed record TransferResult(bool Success, string Message, string? ConfirmationId)
{
    public static TransferResult Fail(string message) => new(false, message, null);
}

/// <summary>A newly generated customer: accounts plus their history, in insertion order.</summary>
public sealed record GeneratedCustomer(IReadOnlyList<Account> Accounts, IReadOnlyList<Transaction> Transactions);

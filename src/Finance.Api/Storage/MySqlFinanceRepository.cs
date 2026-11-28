using Dapper;
using Globalcorp.Finance.Domain;
using MySqlConnector;

namespace Globalcorp.Finance.Storage;

/// <summary>
/// MySQL 8.4 storage via Dapper. The schema is owned by the Liquibase changelog in
/// <c>db/changelog</c> (applied by Harness Database DevOps); this class never creates tables.
/// </summary>
public sealed class MySqlFinanceRepository(MySqlDataSource dataSource) : IFinanceRepository
{
    public async Task EnsureCustomerAsync(string username, CustomerGenerator generator, CancellationToken ct)
    {
        await using MySqlConnection conn = await dataSource.OpenConnectionAsync(ct);
        await using MySqlTransaction tx = await conn.BeginTransactionAsync(ct);

        // INSERT IGNORE takes a row lock on the new key. A concurrent first request for the same
        // user blocks here until this transaction commits, then sees 0 rows inserted and the data.
        int inserted = await conn.ExecuteAsync(new CommandDefinition(
            "INSERT IGNORE INTO customers (username) VALUES (@username)", new { username }, tx, cancellationToken: ct));

        if (inserted == 1)
        {
            GeneratedCustomer customer = generator.Generate(username);
            int order = 0;
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO accounts (id, username, account_type, name, masked_number, balance, currency, sort_order)
                VALUES (@Id, @Username, @Type, @Name, @MaskedNumber, @Balance, @Currency, @SortOrder)
                """,
                customer.Accounts.Select(a => new
                {
                    a.Id, Username = username, Type = a.Type.ToString(), a.Name, a.MaskedNumber, a.Balance, a.Currency,
                    SortOrder = order++,
                }),
                tx, cancellationToken: ct));
            await InsertTransactionsAsync(conn, tx, username, customer.Transactions, ct);
        }

        // No in-process "known users" cache on purpose: a demo database reset must regenerate
        // customers immediately, without restarting pods.
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<Account>> GetAccountsAsync(string username, CancellationToken ct)
    {
        await using MySqlConnection conn = await dataSource.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<AccountRow>(new CommandDefinition(
            $"SELECT {AccountColumns} FROM accounts WHERE username = @username ORDER BY sort_order",
            new { username }, cancellationToken: ct));
        return rows.Select(r => r.ToAccount()).ToList();
    }

    public async Task<IReadOnlyList<Transaction>> GetTransactionsAsync(string username, string? accountId, int limit, CancellationToken ct)
    {
        await using MySqlConnection conn = await dataSource.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<TransactionRow>(new CommandDefinition(
            """
            SELECT id, account_id AS AccountId, tx_date AS TxDate, description, category, amount
            FROM transactions
            WHERE username = @username AND (@accountId IS NULL OR account_id = @accountId)
            ORDER BY tx_date DESC, seq DESC
            LIMIT @limit
            """,
            new { username, accountId, limit }, cancellationToken: ct));
        return rows.Select(r => r.ToTransaction()).ToList();
    }

    public async Task<TransferOutcome> TransferAsync(string username, TransferCommand c, CancellationToken ct)
    {
        await using MySqlConnection conn = await dataSource.OpenConnectionAsync(ct);
        await using MySqlTransaction tx = await conn.BeginTransactionAsync(ct);

        // Lock both rows in a fixed order (by id) so opposite transfers can't deadlock.
        var locked = (await conn.QueryAsync<AccountRow>(new CommandDefinition(
                $"SELECT {AccountColumns} FROM accounts WHERE username = @username AND id IN (@fromId, @toId) ORDER BY id FOR UPDATE",
                new { username, fromId = c.FromAccountId, toId = c.ToAccountId }, tx, cancellationToken: ct)))
            .Select(r => r.ToAccount())
            .ToDictionary(a => a.Id);

        Account? source = locked.GetValueOrDefault(c.FromAccountId);
        Account? target = locked.GetValueOrDefault(c.ToAccountId);
        TransferStatus status = TransferRules.Check(source, target, c.Amount);
        if (status != TransferStatus.Completed)
        {
            await tx.RollbackAsync(ct);
            return new TransferOutcome(status, source, target);
        }

        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE accounts SET balance = balance + @delta WHERE id = @id",
            new[] { new { id = source!.Id, delta = -c.Amount }, new { id = target!.Id, delta = c.Amount } },
            tx, cancellationToken: ct));
        var (debit, credit) = TransferRules.Entries(source, target, c);
        await InsertTransactionsAsync(conn, tx, username, [debit, credit], ct);
        await tx.CommitAsync(ct);

        return new TransferOutcome(status, source with { Balance = source.Balance - c.Amount }, target with { Balance = target.Balance + c.Amount });
    }

    public async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        try
        {
            await using MySqlConnection conn = await dataSource.OpenConnectionAsync(ct);
            // Fails if the Liquibase changelog hasn't been applied yet.
            await conn.ExecuteScalarAsync<int?>(new CommandDefinition("SELECT 1 FROM customers LIMIT 1", cancellationToken: ct));
            return true;
        }
        catch (MySqlException)
        {
            return false;
        }
    }

    private static Task InsertTransactionsAsync(
        MySqlConnection conn, MySqlTransaction tx, string username, IEnumerable<Transaction> transactions, CancellationToken ct) =>
        conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO transactions (id, account_id, username, tx_date, description, category, amount)
            VALUES (@Id, @AccountId, @Username, @TxDate, @Description, @Category, @Amount)
            """,
            transactions.Select(t => new
            {
                t.Id, t.AccountId, Username = username, TxDate = t.Date.ToDateTime(TimeOnly.MinValue),
                t.Description, t.Category, t.Amount,
            }),
            tx, cancellationToken: ct));

    private const string AccountColumns =
        "id, account_type AS AccountType, name, masked_number AS MaskedNumber, balance, currency";

    private sealed class AccountRow
    {
        public string Id { get; init; } = "";
        public string AccountType { get; init; } = "";
        public string Name { get; init; } = "";
        public string MaskedNumber { get; init; } = "";
        public decimal Balance { get; init; }
        public string Currency { get; init; } = "";

        public Account ToAccount() =>
            new(Id, Enum.Parse<Domain.AccountType>(AccountType), Name, MaskedNumber, Balance, Currency);
    }

    private sealed class TransactionRow
    {
        public string Id { get; init; } = "";
        public string AccountId { get; init; } = "";
        public DateTime TxDate { get; init; }
        public string Description { get; init; } = "";
        public string Category { get; init; } = "";
        public decimal Amount { get; init; }

        public Transaction ToTransaction() =>
            new(Id, AccountId, DateOnly.FromDateTime(TxDate), Description, Category, Amount);
    }
}

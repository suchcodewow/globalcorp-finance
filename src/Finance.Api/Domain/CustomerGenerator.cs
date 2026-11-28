namespace Globalcorp.Finance.Domain;

/// <summary>
/// Generates a believable banking customer from a username. Deterministic: the same username
/// and "today" always produce the same accounts and history (seeded System.Random is stable
/// across .NET versions).
/// </summary>
public sealed class CustomerGenerator(TimeProvider clock)
{
    private static readonly (string Category, string Merchant)[] Merchants =
    [
        ("Groceries", "Whole Harvest Market"), ("Groceries", "FreshCo"), ("Dining", "Blue Door Bistro"),
        ("Dining", "Corner Coffee"), ("Transport", "Metro Transit"), ("Transport", "QuickFuel"),
        ("Utilities", "City Power & Light"), ("Utilities", "Streamline Internet"),
        ("Shopping", "Globalcorp Retail"), ("Entertainment", "StreamBox"),
        ("Health", "Wellspring Pharmacy"), ("Travel", "SkyHigh Airlines"),
    ];

    private static readonly string[] Employers =
    [
        "Northwind Traders", "Contoso Ltd", "Fabrikam Inc", "Tailspin Toys", "Litware Systems",
        "Adventure Works", "Proseware", "Wingtip Partners",
    ];

    private static readonly string[] Tickers = ["AAPL", "MSFT", "NVDA", "AMZN", "GOOG", "COST", "PEP", "ADBE", "CSCO", "AVGO"];

    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().Date);

    public GeneratedCustomer Generate(string username)
    {
        var random = new Random(Seeds.ToRandomSeed(Seeds.ForUser(username)));
        DateOnly today = Today;

        var accounts = new List<Account>
        {
            NewAccount(random, AccountType.CHECKING, "Everyday Checking", 800, 12_000),
            NewAccount(random, AccountType.SAVINGS, "High-Yield Savings", 2_000, 85_000),
        };
        if (random.Next(100) < 75)
        {
            accounts.Add(NewAccount(random, AccountType.CREDIT_CARD, "Globalcorp Rewards Visa", 0, 6_500));
        }
        if (random.Next(100) < 45)
        {
            accounts.Add(NewAccount(random, AccountType.BROKERAGE, "Self-Directed Brokerage", 5_000, 250_000));
        }

        var transactions = new List<Transaction>();
        foreach (Account account in accounts)
        {
            int count = account.Type == AccountType.BROKERAGE ? 6 : 18 + random.Next(12);
            var history = new List<Transaction>(count);
            for (int i = 0; i < count; i++)
            {
                history.Add(NewTransaction(random, account, today));
            }
            // Insert oldest first, so "newest first" means "latest date, then latest inserted".
            transactions.AddRange(history.OrderBy(t => t.Date));
        }
        return new GeneratedCustomer(accounts, transactions);
    }

    private static Account NewAccount(Random random, AccountType type, string name, int min, int max) =>
        new(NewId(random), type, name, "•••• " + random.Next(10_000).ToString("D4"), Money(random, min, max), "USD");

    private static Transaction NewTransaction(Random random, Account account, DateOnly today)
    {
        DateOnly date = today.AddDays(-random.Next(60));
        string id = NewId(random);
        switch (account.Type)
        {
            case AccountType.BROKERAGE:
                bool buy = random.Next(2) == 0;
                string ticker = Tickers[random.Next(Tickers.Length)];
                decimal trade = Money(random, 200, 5_000);
                return new(id, account.Id, date, (buy ? "Buy " : "Sell ") + ticker, "Investments", buy ? -trade : trade);
            case AccountType.SAVINGS:
                return random.Next(4) == 0
                    ? new(id, account.Id, date, "Interest payment", "Interest", Money(random, 2, 90))
                    : new(id, account.Id, date, "Transfer from checking", "Transfer", Money(random, 50, 1_500));
            default:
                if (account.Type == AccountType.CHECKING && random.Next(8) == 0)
                {
                    string employer = Employers[random.Next(Employers.Length)];
                    return new(id, account.Id, date, "Payroll deposit - " + employer, "Income", Money(random, 1_800, 5_200));
                }
                var (category, merchant) = Merchants[random.Next(Merchants.Length)];
                return new(id, account.Id, date, merchant, category, -Money(random, 4, 320));
        }
    }

    private static decimal Money(Random random, int min, int max) =>
        Math.Round(min + (decimal)random.NextDouble() * (max - min), 2, MidpointRounding.AwayFromZero);

    private static string NewId(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes).ToString();
    }
}

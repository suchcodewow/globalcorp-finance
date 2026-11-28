using Globalcorp.Finance.Domain;

namespace Globalcorp.Finance.Tests;

public class CustomerGeneratorTests
{
    private readonly CustomerGenerator _generator = new(new FixedTimeProvider());

    [Test]
    public void SameUsernameAlwaysGeneratesTheSameCustomer()
    {
        var first = _generator.Generate("jdoe");
        var second = new CustomerGenerator(new FixedTimeProvider()).Generate("jdoe");

        Assert.That(second.Accounts, Is.EqualTo(first.Accounts));
        Assert.That(second.Transactions, Is.EqualTo(first.Transactions));
    }

    [Test]
    public void DifferentUsernamesGetDifferentCustomers()
    {
        Assert.That(_generator.Generate("alice").Accounts, Is.Not.EqualTo(_generator.Generate("bob").Accounts));
    }

    [TestCase("a"), TestCase("b"), TestCase("c"), TestCase("jdoe"), TestCase("zz-top")]
    public void EveryCustomerHasCheckingAndSavingsFirst(string username)
    {
        var accounts = _generator.Generate(username).Accounts;
        Assert.That(accounts[0].Type, Is.EqualTo(AccountType.CHECKING));
        Assert.That(accounts[1].Type, Is.EqualTo(AccountType.SAVINGS));
        Assert.That(accounts, Has.All.Matches<Account>(a => a.Balance >= 0 && a.Currency == "USD"));
        Assert.That(accounts.Select(a => a.Id), Is.Unique);
    }

    [Test]
    public void HistoryIsWithinTheLastSixtyDaysAndBelongsToTheCustomersAccounts()
    {
        var customer = _generator.Generate("jdoe");
        var today = _generator.Today;
        var accountIds = customer.Accounts.Select(a => a.Id).ToHashSet();

        Assert.That(customer.Transactions, Has.All.Matches<Transaction>(t =>
            t.Date <= today && t.Date > today.AddDays(-60) && accountIds.Contains(t.AccountId)));
        Assert.That(customer.Transactions.Select(t => t.Id), Is.Unique);
    }

    [Test]
    public void MoneyHasAtMostTwoDecimals()
    {
        var customer = _generator.Generate("jdoe");
        Assert.That(customer.Accounts.Select(a => a.Balance).Concat(customer.Transactions.Select(t => t.Amount)),
            Has.All.Matches<decimal>(m => m == Math.Round(m, 2)));
    }

    [Test]
    public void MaskedNumbersLookLikeCards()
    {
        Assert.That(_generator.Generate("jdoe").Accounts, Has.All.Matches<Account>(a =>
            a.MaskedNumber.StartsWith("•••• ") && a.MaskedNumber.Length == 9));
    }
}

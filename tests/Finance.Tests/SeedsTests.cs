using Globalcorp.Finance.Domain;

namespace Globalcorp.Finance.Tests;

public class SeedsTests
{
    // Reference values from Java: UUID.nameUUIDFromBytes("finance:<user>").getMostSignificantBits()
    [TestCase("jdoe", 4513881073111416469L)]
    [TestCase("alice", -8413243180273879627L)]
    [TestCase("webtester", 1425413379319938582L)]
    public void MatchesTheJavaDerivationUsedByEveryGlobalcorpService(string username, long expected)
    {
        Assert.That(Seeds.ForUser(username), Is.EqualTo(expected));
    }

    [Test]
    public void DomainChangesTheSeed()
    {
        Assert.That(Seeds.ForUser("jdoe", "retail"), Is.Not.EqualTo(Seeds.ForUser("jdoe", "finance")));
    }

    [Test]
    public void FoldsToAStableInt()
    {
        Assert.That(Seeds.ToRandomSeed(Seeds.ForUser("jdoe")), Is.EqualTo(Seeds.ToRandomSeed(Seeds.ForUser("jdoe"))));
        Assert.That(Seeds.ToRandomSeed(1L << 32), Is.EqualTo(1));
    }
}

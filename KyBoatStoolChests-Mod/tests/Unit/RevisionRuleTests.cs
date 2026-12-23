// RevisionRuleTests.cs - unit tests of the server's revision lead after a ship write (D-042).

using KyBoatStoolChests.Features.StoolChests.Domain;

namespace KyBoatStoolChests.Tests.Unit;

[TestFixture]
public class RevisionRuleTests
{
    [Test]
    public void Ahead_MovesTheRevisionFarBeyondAPlayersOwnWrites()
    {
        Assert.That(RevisionRule.Ahead(1234u), Is.EqualTo(1234u + RevisionRule.Lead));
        Assert.That(RevisionRule.Lead, Is.GreaterThan(120u * 60u),
            "a minute of a player's velocity writes (120 a second) never catches up");
    }

    [Test]
    public void Ahead_FromZero()
    {
        Assert.That(RevisionRule.Ahead(0u), Is.EqualTo(RevisionRule.Lead));
    }

    [Test]
    public void Ahead_NeverWrapsToASmallNumber()
    {
        uint top = uint.MaxValue - 10u;
        Assert.That(RevisionRule.Ahead(top), Is.EqualTo(top), "a wrap would make every player's copy win");
        Assert.That(RevisionRule.Ahead(uint.MaxValue - RevisionRule.Lead), Is.EqualTo(uint.MaxValue));
    }
}

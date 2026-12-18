// BoatSizeRuleTests.cs - unit tests of the rule for the boat chest sizes an admin client reports (D-041).

using System.Collections.Generic;
using BoatStoolChests.Features.StoolChests.Domain;

namespace BoatStoolChests.Tests.Unit;

[TestFixture]
public class BoatSizeRuleTests
{
    [TestCase(15, 8, true)]
    [TestCase(1, 1, true)]
    [TestCase(64, 64, true)]
    [TestCase(0, 4, false)]
    [TestCase(8, 0, false)]
    [TestCase(-3, 4, false)]
    [TestCase(65, 4, false)]
    [TestCase(8, 1000, false)]
    public void IsPlausible_AcceptsOnlyBelievableSizes(int width, int height, bool expected)
    {
        Assert.That(BoatSizeRule.IsPlausible(width, height), Is.EqualTo(expected));
    }

    [Test]
    public void FormatThenParse_GivesTheSameSizes()
    {
        var sizes = new Dictionary<int, SlotSize> { [-811948769] = new(15, 8), [42] = new(8, 4) };
        Dictionary<int, SlotSize> back = BoatSizeRule.Parse(BoatSizeRule.Format(sizes), out int bad);
        Assert.That(bad, Is.EqualTo(0));
        Assert.That(back.Count, Is.EqualTo(2));
        Assert.That(back[-811948769].Width, Is.EqualTo(15));
        Assert.That(back[-811948769].Height, Is.EqualTo(8));
        Assert.That(back[42].Width, Is.EqualTo(8));
    }

    [Test]
    public void Parse_CountsBrokenLinesAndKeepsTheGoodOnes()
    {
        const string text = "7,8,4\nnonsense\n9,0,4\n10,70,4\n11,5\n12,6,3\n";
        Dictionary<int, SlotSize> sizes = BoatSizeRule.Parse(text, out int bad);
        Assert.That(sizes.Keys, Is.EquivalentTo(new[] { 7, 12 }));
        Assert.That(bad, Is.EqualTo(4));
    }

    [Test]
    public void Parse_EmptyOrMissingTextGivesNothing()
    {
        Assert.That(BoatSizeRule.Parse(string.Empty, out int bad).Count, Is.EqualTo(0));
        Assert.That(BoatSizeRule.Parse(null, out int bad2).Count, Is.EqualTo(0));
        Assert.That(bad + bad2, Is.EqualTo(0));
    }

    private static (SlotSize, SlotSize, SlotSize)? Before(SlotSize fields, SlotSize inventory, SlotSize result)
    {
        return (fields, inventory, result);
    }

    [Test]
    public void Pick_FirstReadTakesTheBiggerOfBoth()
    {
        SlotSize size = BoatSizeRule.Pick(null, new SlotSize(8, 4), new SlotSize(8, 30));
        Assert.That((size.Width, size.Height), Is.EqualTo((8, 30)));
    }

    [Test]
    public void Pick_ShrinkOfTheFieldsOnlyIsFollowed()
    {
        var was = new SlotSize(8, 30);
        SlotSize size = BoatSizeRule.Pick(Before(was, was, was), new SlotSize(8, 6), was);
        Assert.That((size.Width, size.Height), Is.EqualTo((8, 6)));
    }

    [Test]
    public void Pick_ShrinkOfTheInventoryOnlyIsFollowed()
    {
        var was = new SlotSize(8, 30);
        SlotSize size = BoatSizeRule.Pick(Before(was, was, was), was, new SlotSize(8, 6));
        Assert.That((size.Width, size.Height), Is.EqualTo((8, 6)));
    }

    [Test]
    public void Pick_NothingMovedKeepsTheLastAnswer()
    {
        var fields = new SlotSize(8, 4);
        var inventory = new SlotSize(8, 30);
        SlotSize size = BoatSizeRule.Pick(Before(fields, inventory, new SlotSize(8, 6)), fields, inventory);
        Assert.That((size.Width, size.Height), Is.EqualTo((8, 6)));
    }

    [Test]
    public void Pick_BothMovedTakesTheBigger()
    {
        var was = new SlotSize(8, 4);
        SlotSize size = BoatSizeRule.Pick(Before(was, was, was), new SlotSize(10, 6), new SlotSize(9, 8));
        Assert.That((size.Width, size.Height), Is.EqualTo((10, 8)));
    }

    [Test]
    public void Settle_FirstReadCountsAtOnce()
    {
        var size = new SlotSize(8, 3);
        var settled = BoatSizeRule.Settle(null, size, 10f);
        Assert.That((settled.Accepted.Width, settled.Accepted.Height), Is.EqualTo((8, 3)));
    }

    [Test]
    public void Settle_AFlashIsIgnored()
    {
        var three = new SlotSize(8, 3);
        var seven = new SlotSize(7, 3);
        var state = BoatSizeRule.Settle(null, three, 0f);
        state = BoatSizeRule.Settle(state, seven, 10f);
        state = BoatSizeRule.Settle(state, seven, 12f);
        state = BoatSizeRule.Settle(state, three, 14f);
        state = BoatSizeRule.Settle(state, three, 30f);
        Assert.That((state.Accepted.Width, state.Accepted.Height), Is.EqualTo((8, 3)),
            "the 7x3 the test run saw for two seconds never counts");
    }

    [Test]
    public void Settle_ASteadySizeCountsAfterTheSettleTime()
    {
        var three = new SlotSize(8, 3);
        var thirty = new SlotSize(8, 30);
        var state = BoatSizeRule.Settle(null, three, 0f);
        state = BoatSizeRule.Settle(state, thirty, 10f);
        Assert.That(state.Accepted.Height, Is.EqualTo(3), "not yet");
        state = BoatSizeRule.Settle(state, thirty, 10f + BoatSizeRule.SettleSeconds - 0.1f);
        Assert.That(state.Accepted.Height, Is.EqualTo(3), "still not");
        state = BoatSizeRule.Settle(state, thirty, 10f + BoatSizeRule.SettleSeconds);
        Assert.That(state.Accepted.Height, Is.EqualTo(30));
    }

    [Test]
    public void Settle_ANewCandidateStartsTheTimeAgain()
    {
        var three = new SlotSize(8, 3);
        var state = BoatSizeRule.Settle(null, three, 0f);
        state = BoatSizeRule.Settle(state, new SlotSize(8, 7), 10f);
        state = BoatSizeRule.Settle(state, new SlotSize(8, 6), 14f);
        state = BoatSizeRule.Settle(state, new SlotSize(8, 6), 16f);
        Assert.That(state.Accepted.Height, Is.EqualTo(3), "8x6 is waited for from second 14, not 10");
        state = BoatSizeRule.Settle(state, new SlotSize(8, 6), 19f);
        Assert.That(state.Accepted.Height, Is.EqualTo(6));
    }

    [Test]
    public void Format_SortsByPrefabHash()
    {
        var sizes = new Dictionary<int, SlotSize> { [9] = new(8, 4), [3] = new(6, 3) };
        Assert.That(BoatSizeRule.Format(sizes), Is.EqualTo("3,6,3\n9,8,4\n"));
    }
}

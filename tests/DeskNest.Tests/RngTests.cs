using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class RngTests
{
    [Fact]
    public void SameSeed_SameSequence()
    {
        var a = new Rng(42);
        var b = new Rng(42);
        Assert.Equal(Enumerable.Range(0, 50).Select(_ => a.NextDouble()), Enumerable.Range(0, 50).Select(_ => b.NextDouble()));
        Assert.NotEqual(new Rng(42).NextDouble(), new Rng(43).NextDouble());
    }

    [Fact]
    public void Values_StayInsideTheUnitInterval()
    {
        var rng = new Rng(1);
        for (int i = 0; i < 100_000; i++) Assert.InRange(rng.NextDouble(), 0.0, 1.0);
    }

    [Fact]
    public void Next_RespectsItsRange()
    {
        var rng = new Rng(7);
        for (int i = 0; i < 10_000; i++) Assert.InRange(rng.Next(3, 6), 3, 5);
        for (int i = 0; i < 1000; i++) Assert.Equal(0, rng.Next(1));
    }

    [Fact]
    public void PickIndex_NeverLandsOnAZeroWeight()
    {
        var rng = new Rng(9);
        var landed = new HashSet<int>();
        for (int i = 0; i < 4000; i++) landed.Add(rng.PickIndex([5, 0, 5]));
        Assert.Equal(new HashSet<int> { 0, 2 }, landed);
    }

    [Fact]
    public void Shuffle_KeepsEveryItemOnce_AndDependsOnTheSeed()
    {
        var source = Enumerable.Range(0, 20).ToList();
        var first = new Rng(3).Shuffle(source);
        var second = new Rng(4).Shuffle(source);
        Assert.Equal(20, first.Count);
        Assert.Equal(source, first.OrderBy(x => x));
        Assert.Equal(new Rng(3).Shuffle(source), first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Pick_ReturnsAnItemFromTheList()
    {
        var items = new[] { "a", "b", "c" };
        var seen = new HashSet<string>();
        var rng = new Rng(11);
        for (int i = 0; i < 500; i++) seen.Add(rng.Pick(items));
        Assert.Equal(items, seen.OrderBy(x => x));
        Assert.Equal("only", new Rng(1).Pick(new[] { "only" }));
    }

    [Fact]
    public void Ids_AreShortAndUnique()
    {
        var ids = Enumerable.Range(0, 2000).Select(_ => Id.New("oc")).ToList();
        Assert.Equal(2000, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Matches("^oc_[0-9a-z]{10}$", id));
    }
}

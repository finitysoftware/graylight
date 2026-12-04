using Graylight.Application.Loading;
using Xunit;

namespace Graylight.Application.UnitTests.Loading;

public sealed class PrefetchTurnsTests
{
    static PrefetchTurns Waiting(int atOnce, params string[] files)
    {
        var turns = new PrefetchTurns(atOnce);
        foreach (string file in files) turns.Add(file);
        return turns;
    }

    [Fact]
    public void Take_WithNobodyWaiting_GivesNoTurn() => Assert.Null(new PrefetchTurns(2).Take(null));

    [Fact]
    public void Take_WithAPlaceFree_GivesTheTurnToWhoeverHasWaitedLongest()
    {
        PrefetchTurns turns = Waiting(2, "a", "b", "c");

        Assert.Equal("a", turns.Take(null));
        Assert.Equal("b", turns.Take(null));
    }

    [Fact]
    public void Take_WithEveryPlaceTaken_GivesNoTurn()
    {
        PrefetchTurns turns = Waiting(2, "a", "b", "c");
        turns.Take(null);
        turns.Take(null);

        Assert.Null(turns.Take(null));
    }

    [Fact]
    public void Return_FreesThePlaceForTheNextInLine()
    {
        PrefetchTurns turns = Waiting(1, "a", "b");
        turns.Take(null);

        turns.Return();

        Assert.Equal("b", turns.Take(null));
        Assert.Null(turns.Take(null));
    }

    [Fact]
    public void AnyTaken_IsTrueFromTheFirstTurnTakenUntilTheLastIsReturned()
    {
        PrefetchTurns turns = Waiting(2, "a", "b");
        Assert.False(turns.AnyTaken);

        turns.Take(null);
        turns.Take(null);
        turns.Return();
        Assert.True(turns.AnyTaken);

        turns.Return();
        Assert.False(turns.AnyTaken);
    }

    // The file a load is waiting for goes ahead of the ones that are only decoded in case they are wanted.
    [Fact]
    public void Take_WithAFileNamedToGoFirst_GivesItTheTurnAheadOfThoseBeforeIt()
    {
        PrefetchTurns turns = Waiting(3, "a", "b", "c");

        Assert.Equal("c", turns.Take("c"));
        Assert.Equal("a", turns.Take("c"));
        Assert.Equal("b", turns.Take(null));
    }

    [Fact]
    public void Take_WithAFileNamedThatIsNotWaiting_GoesByTheOrderOfWaiting()
    {
        PrefetchTurns turns = Waiting(2, "a", "b");

        Assert.Equal("a", turns.Take("elsewhere"));
    }

    [Fact]
    public void Take_OfTheFileNamedToGoFirst_StillNeedsAFreePlace()
    {
        PrefetchTurns turns = Waiting(1, "a", "b");
        turns.Take(null);

        Assert.Null(turns.Take("b"));
    }
}

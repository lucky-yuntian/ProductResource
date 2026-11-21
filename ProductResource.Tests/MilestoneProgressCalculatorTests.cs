using ProductResource.Server.Services;

namespace ProductResource.Tests;

public sealed class MilestoneProgressCalculatorTests
{
    [Fact]
    public void CompletedStageIsAlwaysOneHundredPercent()
    {
        var result = MilestoneProgressCalculator.Calculate(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 5), true, false, new DateOnly(2026, 11, 6));

        Assert.Equal(100, result.Percent);
        Assert.Equal("Completed", result.Status);
    }

    [Fact]
    public void StageBeforeStartHasZeroProgress()
    {
        var result = MilestoneProgressCalculator.Calculate(new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 20), null, false, false, new DateOnly(2026, 11, 9));

        Assert.Equal(0, result.Percent);
        Assert.Equal("Pending", result.Status);
    }

    [Fact]
    public void OverdueStageIsCappedAtNinetyNinePercent()
    {
        var result = MilestoneProgressCalculator.Calculate(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), null, false, false, new DateOnly(2026, 11, 11));

        Assert.Equal(99, result.Percent);
        Assert.Equal("Delayed", result.Status);
    }

    [Fact]
    public void MissingDatesDoNotInventProgress()
    {
        var result = MilestoneProgressCalculator.Calculate(null, new DateOnly(2026, 11, 10), null, false, false, new DateOnly(2026, 11, 5));

        Assert.Null(result.Percent);
        Assert.Equal("Pending", result.Status);
    }

    [Fact]
    public void BlockedStageRetainsItsDateBasedProgress()
    {
        var result = MilestoneProgressCalculator.Calculate(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 11), null, false, true, new DateOnly(2026, 11, 6));

        Assert.Equal(50, result.Percent);
        Assert.Equal("Blocked", result.Status);
    }

    [Fact]
    public void AggregateCountsUnstartedStagesAsZero()
    {
        var result = MilestoneProgressCalculator.Aggregate([80, null, 100]);

        Assert.Equal(60, result);
    }

    [Fact]
    public void AggregateReturnsNullWhenThereAreNoStages()
    {
        Assert.Null(MilestoneProgressCalculator.Aggregate([]));
    }

    [Fact]
    public void AggregateReturnsCompletedPercentWhenAllStagesAreComplete()
    {
        Assert.Equal(100, MilestoneProgressCalculator.Aggregate([100, 100]));
    }
}

using Ride.Contracts;

namespace Ride.Contracts.Tests;

public sealed class TripStatusesTests
{
    [Theory]
    [InlineData(TripStatuses.Requested, TripStatuses.Matched)]
    [InlineData(TripStatuses.Requested, TripStatuses.Cancelled)]
    [InlineData(TripStatuses.Matched, TripStatuses.InProgress)]
    [InlineData(TripStatuses.Matched, TripStatuses.Cancelled)]
    [InlineData(TripStatuses.InProgress, TripStatuses.Completed)]
    [InlineData(TripStatuses.InProgress, TripStatuses.Cancelled)]
    public void AllowsValidLifecycleTransitions(string current, string next)
    {
        Assert.True(TripStatuses.CanTransition(current, next));
    }

    [Theory]
    [InlineData(TripStatuses.Requested, TripStatuses.InProgress)]
    [InlineData(TripStatuses.Matched, TripStatuses.Completed)]
    [InlineData(TripStatuses.Completed, TripStatuses.Cancelled)]
    [InlineData(TripStatuses.Cancelled, TripStatuses.Matched)]
    public void RejectsSkippedAndTerminalTransitions(string current, string next)
    {
        Assert.False(TripStatuses.CanTransition(current, next));
    }

    [Theory]
    [InlineData(TripStatuses.Requested)]
    [InlineData(TripStatuses.Matched)]
    [InlineData(TripStatuses.InProgress)]
    [InlineData(TripStatuses.Completed)]
    [InlineData(TripStatuses.Cancelled)]
    public void RecognizesSupportedStatuses(string status)
    {
        Assert.True(TripStatuses.IsKnown(status));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Unknown")]
    [InlineData("completed")]
    public void RejectsUnknownStatuses(string status)
    {
        Assert.False(TripStatuses.IsKnown(status));
    }
}

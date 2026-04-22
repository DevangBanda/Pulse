using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class ReconnectBackoffTests
{
    [Fact]
    public void NextDelay_Doubles_From_Base_And_Caps_At_Max()
    {
        // jitterFraction 0 => deterministic doubling: 1,2,4,8,16,30(cap),30...
        var backoff = new ReconnectBackoff(
            baseDelay: TimeSpan.FromSeconds(1),
            maxDelay: TimeSpan.FromSeconds(30),
            jitterFraction: 0.0,
            seed: 123);

        var seconds = new List<double>();
        for (var i = 0; i < 7; i++)
            seconds.Add(backoff.NextDelay().TotalSeconds);

        seconds.Should().Equal(1, 2, 4, 8, 16, 30, 30);
    }

    [Fact]
    public void NextDelay_WithJitter_StaysWithinBounds_And_IsRepeatableForSeed()
    {
        var a = new ReconnectBackoff(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), 0.2, seed: 42);
        var b = new ReconnectBackoff(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), 0.2, seed: 42);

        for (var attempt = 0; attempt < 6; attempt++)
        {
            var da = a.NextDelay();
            var db = b.NextDelay();
            db.Should().Be(da); // same seed => identical sequence

            var nominal = Math.Min(1.0 * Math.Pow(2, attempt), 30.0);
            da.TotalSeconds.Should().BeInRange(nominal * 0.8, nominal * 1.2);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task FakeScheduler_RecordsRequestedDelays_InOrder()
    {
        var fake = new FakeDelayScheduler();
        await fake.Delay(TimeSpan.FromSeconds(1), default);
        await fake.Delay(TimeSpan.FromSeconds(2), default);
        await fake.Delay(TimeSpan.FromSeconds(4), default);

        fake.RequestedDelays.Should().Equal(
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4));
    }
}

/// <summary>Test double: records requested delays and returns immediately.</summary>
public sealed class FakeDelayScheduler : IDelayScheduler
{
    public List<TimeSpan> RequestedDelays { get; } = new();
    public System.Threading.Tasks.Task Delay(TimeSpan delay, System.Threading.CancellationToken ct)
    {
        RequestedDelays.Add(delay);
        return System.Threading.Tasks.Task.CompletedTask;
    }
}

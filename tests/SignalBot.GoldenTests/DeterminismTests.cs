using FluentAssertions;
using Xunit;

namespace SignalBot.GoldenTests;

public class DeterminismTests
{
    [Theory]
    [InlineData("buyers-not-rewarded")]
    [InlineData("sellers-not-rewarded")]
    public void Same_session_twice_is_byte_identical(string session)
    {
        string first = SignalProjection.Project(ReplayHarness.Run(session));
        string second = SignalProjection.Project(ReplayHarness.Run(session));
        second.Should().Be(first, "logic-derived signal fields must be deterministic (02 §4)");
    }
}

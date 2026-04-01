using FluentAssertions;
using Xunit;

namespace SignalBot.IntegrationTests;

public sealed class SolutionBuildsTests
{
    [Fact]
    public void CoreAssembly_IsLoadable()
    {
        var asm = typeof(SignalBot.Core.AssemblyMarker).Assembly;
        asm.GetName().Name.Should().Be("SignalBot.Core");
    }
}

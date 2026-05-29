using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.App.Tui;
using Spectre.Console.Testing;
using Xunit;

namespace SignalBot.UnitTests.Tui;

public sealed class TuiHostedServiceTests
{
    [Fact]
    public void ShouldRun_is_false_when_output_is_redirected()
    {
        TuiHostedService.ShouldRun(outputRedirected: true).Should().BeFalse();
        TuiHostedService.ShouldRun(outputRedirected: false).Should().BeTrue();
    }

    [Fact]
    public async Task Start_and_stop_are_noop_when_not_interactive()
    {
        var channel = Channel.CreateBounded<UiSnapshot>(1);
        var svc = new TuiHostedService(
            channel.Reader, new SignalFeed(5), new TuiRenderer(),
            new TestConsole(), Serilog.Log.Logger, refreshHz: 7, outputRedirected: true);

        await svc.StartAsync(CancellationToken.None); // must not start the live loop
        await svc.StopAsync(CancellationToken.None);  // must return promptly

        true.Should().BeTrue(); // reaching here without hang/throw is the assertion
    }
}

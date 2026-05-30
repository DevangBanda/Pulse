using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SignalBot.Alerts;
using SignalBot.App.Tui;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class TuiCompositionTests
{
    private static WebApplicationFactory<Program> Factory(bool tuiEnabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("SignalBot:Tui:Enabled", tuiEnabled ? "true" : "false")
             .UseSetting("SignalBot:MarketData:Source", "fake"));

    [Fact]
    public void When_enabled_tui_services_and_sink_are_registered()
    {
        using var f = Factory(tuiEnabled: true);
        var sp = f.Services;

        sp.GetService<UiStateAggregator>().Should().NotBeNull();
        sp.GetService<SignalFeed>().Should().NotBeNull();
        sp.GetService<TuiRenderer>().Should().NotBeNull();
        sp.GetService<UiSnapshotPublisher>().Should().NotBeNull();

        var sinks = sp.GetRequiredService<IReadOnlyList<IAlertSink>>();
        sinks.Any(s => s is TuiAlertSink).Should().BeTrue();
    }

    [Fact]
    public void When_disabled_no_tui_sink_is_registered()
    {
        using var f = Factory(tuiEnabled: false);
        var sp = f.Services;

        sp.GetService<UiStateAggregator>().Should().BeNull();
        var sinks = sp.GetRequiredService<IReadOnlyList<IAlertSink>>();
        sinks.Any(s => s is TuiAlertSink).Should().BeFalse();
    }
}

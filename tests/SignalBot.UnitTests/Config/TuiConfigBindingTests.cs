using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using SignalBot.Core.Config;
using Xunit;

namespace SignalBot.UnitTests.Config;

public sealed class TuiConfigBindingTests
{
    [Fact]
    public void Tui_defaults_are_disabled_with_sane_values()
    {
        var cfg = new AppConfig();
        cfg.Tui.Enabled.Should().BeFalse();
        cfg.Tui.RefreshHz.Should().Be(7);
        cfg.Tui.DepthLevels.Should().Be(10);
        cfg.Tui.RecentTrades.Should().Be(30);
        cfg.Tui.RecentSignals.Should().Be(12);
        cfg.Tui.SnapshotThrottleMs.Should().Be(100);
        cfg.Tui.Symbol.Should().BeNull();
    }

    [Fact]
    public void Tui_binds_from_SignalBot_section()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SignalBot:Tui:Enabled"] = "true",
                ["SignalBot:Tui:Symbol"] = "NQ",
                ["SignalBot:Tui:RefreshHz"] = "10",
                ["SignalBot:Tui:DepthLevels"] = "8",
            })
            .Build();

        var app = config.GetSection("SignalBot").Get<AppConfig>()!;

        app.Tui.Enabled.Should().BeTrue();
        app.Tui.Symbol.Should().Be("NQ");
        app.Tui.RefreshHz.Should().Be(10);
        app.Tui.DepthLevels.Should().Be(8);
    }
}

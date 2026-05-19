using FluentAssertions;
using SignalBot.App;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class StartupBannerTests
{
    [Fact]
    public void ConfigHash_is_stable_for_identical_config_bytes()
    {
        var bytes = "{\"a\":1}"u8.ToArray();

        var h1 = StartupBanner.ComputeConfigHash(bytes);
        var h2 = StartupBanner.ComputeConfigHash(bytes);

        h1.Should().Be(h2);
        h1.Should().HaveLength(12, "we log a short stable prefix of the SHA-256");
    }

    [Fact]
    public void ConfigHash_changes_when_config_bytes_change()
    {
        var a = StartupBanner.ComputeConfigHash("{\"a\":1}"u8.ToArray());
        var b = StartupBanner.ComputeConfigHash("{\"a\":2}"u8.ToArray());

        a.Should().NotBe(b);
    }

    [Fact]
    public void Version_is_non_empty()
    {
        StartupBanner.Version.Should().NotBeNullOrWhiteSpace();
    }
}

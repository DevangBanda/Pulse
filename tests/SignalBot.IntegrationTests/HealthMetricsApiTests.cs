using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class HealthMetricsApiTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public HealthMetricsApiTests(TestApp app) => _app = app;

    [Fact]
    public async Task Api_metrics_returns_the_counter_shape()
    {
        var client = _app.CreateClient();
        var metrics = await client.GetFromJsonAsync<MetricsResponse>("/api/metrics");
        metrics.Should().NotBeNull();
        metrics!.ChannelDepths.Should().NotBeNull();
        metrics.FeedEventsPerSec.Should().NotBeNull();
        metrics.SignalsSuppressedTotal.Should().NotBeNull();
    }

    [Fact]
    public async Task Api_health_returns_per_symbol_states()
    {
        var client = _app.CreateClient();
        var health = await client.GetFromJsonAsync<HealthResponse>("/api/health");
        health.Should().NotBeNull();
        health!.Symbols.Should().NotBeNull();
    }

    [Fact]
    public async Task Bare_health_alias_returns_200_or_503()
    {
        var client = _app.CreateClient();
        var resp = await client.GetAsync("/health");
        ((int)resp.StatusCode).Should().BeOneOf(200, 503);
    }

    [Fact]
    public async Task Bare_metrics_alias_exists()
    {
        var client = _app.CreateClient();
        var resp = await client.GetAsync("/metrics");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed record MetricsResponse(
        System.Collections.Generic.Dictionary<string, double> FeedEventsPerSec,
        System.Collections.Generic.Dictionary<string, int> ChannelDepths,
        System.Collections.Generic.Dictionary<string, long> SignalsSuppressedTotal,
        double ProcessingLatencyP50Ms,
        double ProcessingLatencyP99Ms,
        long ReconnectsTotal);

    private sealed record HealthResponse(
        System.Collections.Generic.Dictionary<string, string> Symbols,
        bool Healthy);
}

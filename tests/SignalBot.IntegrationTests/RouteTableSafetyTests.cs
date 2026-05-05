using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class RouteTableSafetyTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public RouteTableSafetyTests(TestApp app) => _app = app;

    // ADR-0006 / 07 §9: the dashboard is read+annotate only. No endpoint may
    // expose anything that looks like order routing or execution.
    private static readonly Regex Forbidden =
        new(@"order|execute|submit|route|flatten|\btrade\b|\bsell\b|\bbuy\b|cancel|position",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void No_mapped_route_matches_an_execution_pattern()
    {
        // Touch the server so the endpoint table is built.
        _ = _app.CreateClient();

        var dataSource = _app.Services.GetRequiredService<EndpointDataSource>();
        var patterns = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? "")
            .ToList();

        patterns.Should().NotBeEmpty("the app must map at least the /api routes");

        var offenders = patterns.Where(p => Forbidden.IsMatch(p)).ToList();
        offenders.Should().BeEmpty(
            "no route may look like order execution (ADR-0006); offending: {0}",
            string.Join(", ", offenders));
    }
}

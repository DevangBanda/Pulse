using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace SignalBot.IntegrationTests.Safety;

/// <summary>
/// CI gate: asserts no route exposes an order-execution or trade-submission surface
/// (ADR-0006, 07 §9, 08 §5, 09 §4.4). The dashboard is read+annotate only.
/// </summary>
[Collection("WebApp")]
public sealed class RouteTableTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public RouteTableTests(TestApp app) => _app = app;

    private static readonly Regex Forbidden =
        new(@"order|execute|submit|route|flatten|\btrade\b|\bsell\b|\bbuy\b|cancel|position",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void No_endpoint_exposes_an_order_or_execution_route()
    {
        // Touch the server so the endpoint table is built.
        _ = _app.CreateClient();

        var dataSource = _app.Services.GetRequiredService<EndpointDataSource>();
        var patterns = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? "")
            .ToList();

        patterns.Should().NotBeEmpty("the app must register its /api routes");

        var offenders = patterns.Where(p => Forbidden.IsMatch(p)).ToList();
        offenders.Should().BeEmpty(
            "no route may contain execution language (ADR-0006); offending: {0}",
            string.Join(", ", offenders));
    }
}

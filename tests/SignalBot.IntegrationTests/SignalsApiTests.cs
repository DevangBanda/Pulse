using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class SignalsApiTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public SignalsApiTests(TestApp app) => _app = app;

    private async Task<Guid> SeedSignalAsync()
    {
        using var scope = _app.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISignalRepository>();
        var id = Guid.NewGuid();
        await repo.InsertAsync(TestSignals.Make(id), CancellationToken.None);
        return id;
    }

    [Fact]
    public async Task Get_detail_returns_signal_with_empty_annotations()
    {
        var id = await SeedSignalAsync();
        var client = _app.CreateClient();

        var resp = await client.GetAsync($"/api/signals/{id}");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        var detail = await resp.Content.ReadFromJsonAsync<DetailResponse>();
        detail!.Signal.Id.Should().Be(id.ToString());
        detail.Outcome.Should().BeNull();
        detail.Snapshots.Should().BeEmpty();
        detail.Tags.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_unknown_signal_returns_404()
    {
        var client = _app.CreateClient();
        var resp = await client.GetAsync($"/api/signals/{Guid.NewGuid()}");
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_outcome_creates_outcome_then_detail_includes_it()
    {
        var id = await SeedSignalAsync();
        var client = _app.CreateClient();

        var body = new
        {
            wasTaken = true,
            result = "WIN",
            entryPrice = 6424.00,
            exitPrice = 6420.00,
            userNotes = "clean setup"
        };

        var put = await client.PutAsJsonAsync($"/api/signals/{id}/outcome", body);
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var detail = await client.GetFromJsonAsync<DetailResponse>($"/api/signals/{id}");
        detail!.Outcome.Should().NotBeNull();
        detail.Outcome!.Result.Should().Be("WIN");
        detail.Outcome.WasTaken.Should().BeTrue();
    }

    [Fact]
    public async Task Post_tag_adds_tag_visible_in_detail()
    {
        var id = await SeedSignalAsync();
        var client = _app.CreateClient();

        var post = await client.PostAsJsonAsync($"/api/signals/{id}/tags", new { tag = "clean-break" });
        post.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var detail = await client.GetFromJsonAsync<DetailResponse>($"/api/signals/{id}");
        detail!.Tags.Should().Contain("clean-break");
    }

    // Local response shapes (mirrors server DTOs — only the fields we assert on).
    private sealed record SignalSummary(string Id);
    private sealed record OutcomeResponse(bool? WasTaken, string? Result);
    private sealed record DetailResponse(
        SignalSummary Signal,
        OutcomeResponse? Outcome,
        System.Collections.Generic.List<object> Snapshots,
        System.Collections.Generic.List<string> Tags);
}

using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class LevelsApiTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public LevelsApiTests(TestApp app) => _app = app;

    private static object ValidBody(decimal price = 6425.00m, int strength = 9) => new
    {
        sourceSymbol = "SPX",
        tradeSymbol = "ES",
        levelPrice = price,
        levelType = "CALL_WALL",
        bias = "Resistance",
        strength,
        notes = "gex"
    };

    [Fact]
    public async Task Post_then_Get_round_trips()
    {
        var client = _app.CreateClient();

        var post = await client.PostAsJsonAsync("/api/levels", ValidBody());
        post.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await post.Content.ReadFromJsonAsync<LevelResponse>();
        created!.Id.Should().NotBeNullOrEmpty();

        var list = await client.GetFromJsonAsync<LevelResponse[]>("/api/levels?symbol=ES&active=true");
        list.Should().Contain(l => l.Id == created.Id && l.LevelPrice == 6425.00m);
    }

    [Fact]
    public async Task Post_invalid_returns_400_with_field_errors()
    {
        var client = _app.CreateClient();

        var post = await client.PostAsJsonAsync("/api/levels", ValidBody(strength: 99));
        post.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await post.Content.ReadFromJsonAsync<ErrorResponse>();
        problem!.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Put_updates_then_Delete_soft_deletes()
    {
        var client = _app.CreateClient();
        var created = await (await client.PostAsJsonAsync("/api/levels", ValidBody())).Content.ReadFromJsonAsync<LevelResponse>();

        var put = await client.PutAsJsonAsync($"/api/levels/{created!.Id}", ValidBody(price: 6430.00m, strength: 8));
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var del = await client.DeleteAsync($"/api/levels/{created.Id}");
        del.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var active = await client.GetFromJsonAsync<LevelResponse[]>("/api/levels?symbol=ES&active=true");
        active.Should().NotContain(l => l.Id == created.Id);
    }

    [Fact]
    public async Task Put_unknown_id_returns_404()
    {
        var client = _app.CreateClient();
        var unknownId = Guid.NewGuid().ToString();

        var put = await client.PutAsJsonAsync($"/api/levels/{unknownId}", ValidBody());

        put.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_unknown_id_returns_404()
    {
        var client = _app.CreateClient();
        var unknownId = Guid.NewGuid().ToString();

        var del = await client.DeleteAsync($"/api/levels/{unknownId}");

        del.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private sealed record LevelResponse(string Id, decimal LevelPrice, string Bias, int Strength);
    private sealed record ErrorResponse(string[] Errors);
}

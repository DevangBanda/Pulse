using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SignalBot.Core.Config;
using SignalBot.Core.Time;
using SignalBot.Journal.Data;
using Xunit;

namespace SignalBot.IntegrationTests;

[Collection("WebApp")]
public sealed class AppStartupTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AppStartupTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("SignalBot:DatabasePath",
                Path.Combine(Path.GetTempPath(), $"signalbot_startup_{Guid.NewGuid():N}.db"));
        });
    }

    [Fact]
    public async Task App_StartsWithoutException()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/");
        var status = (int)response.StatusCode;
        // Static file serving returns 200 or 404 (no wwwroot in test env); either means app started.
        (status == 200 || status == 404).Should().BeTrue(
            $"expected 200 or 404 but got {status}");
    }

    [Fact]
    public void App_RegistersRequiredServices()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        sp.GetService<AppConfig>().Should().NotBeNull("AppConfig must be registered");
        sp.GetService<IClock>().Should().NotBeNull("IClock must be registered");
        sp.GetService<SqliteConnectionFactory>().Should().NotBeNull("SqliteConnectionFactory must be registered");
        sp.GetService<IMigrationRunner>().Should().NotBeNull("IMigrationRunner must be registered");
    }

    [Fact]
    public void AppConfig_IsValidOnStartup()
    {
        using var scope = _factory.Services.CreateScope();
        var cfg = scope.ServiceProvider.GetRequiredService<AppConfig>();

        var act = () => ConfigValidation.Validate(cfg);
        act.Should().NotThrow("default appsettings.json must produce a valid AppConfig");
    }
}

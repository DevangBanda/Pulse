using Microsoft.Extensions.Options;
using Serilog;
using SignalBot.App.Web;
using SignalBot.Core.Channels;
using SignalBot.Core.Config;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Journal.Data;

namespace SignalBot.App;

public static partial class CompositionRoot
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        bool tuiEnabled = builder.Configuration.GetValue<bool>("SignalBot:Tui:Enabled");
        builder.Host.UseSerilog((ctx, lc) =>
        {
            if (tuiEnabled)
            {
                // TUI owns the console; log to file only so Live output is not corrupted.
                lc.MinimumLevel.Information()
                  .WriteTo.File(
                      ctx.Configuration["SignalBot:Tui:LogFilePath"] ?? "logs/signalbot-tui-.log",
                      rollingInterval: RollingInterval.Day,
                      retainedFileCountLimit: 7);
            }
            else
            {
                lc.ReadFrom.Configuration(ctx.Configuration);
            }
        });

        RegisterConfig(builder);
        RegisterInfrastructure(builder.Services);

        builder.Services.AddControllers();

        // Minimal API endpoints use a separate JSON serializer from MVC controllers;
        // this ensures LevelDto properties are camelCase in /api/levels responses.
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

        builder.Services.AddFakeFeedPipeline(builder.Configuration);

        var app = builder.Build();

        ValidateConfig(app);

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseWebSockets();
        app.MapControllers();
        app.MapLevelsApi();
        app.MapSignalsApi();
        app.MapHealthApi();

        app.Map("/ws", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                return;
            }
            var hub = context.RequestServices.GetRequiredService<SignalBot.App.Web.WebSocketHub>();
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await hub.AddClientAsync(socket, new[] { "ES" }, context.RequestAborted);
        });

        return app;
    }

    private static void RegisterConfig(WebApplicationBuilder builder)
    {
        builder.Services.Configure<AppConfig>(
            builder.Configuration.GetSection("SignalBot"));

        builder.Services.AddSingleton<AppConfig>(sp =>
            sp.GetRequiredService<IOptions<AppConfig>>().Value);
    }

    private static void RegisterInfrastructure(IServiceCollection services)
    {
        services.AddSingleton<EventDrivenClock>();
        services.AddSingleton<IClock>(sp => sp.GetRequiredService<EventDrivenClock>());

        services.AddSingleton<SqliteConnectionFactory>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            return new SqliteConnectionFactory(cfg.DatabasePath);
        });

        services.AddSingleton<IMigrationRunner, MigrationRunner>();

        services.AddSingleton(ChannelFactory.CreateInput());
        services.AddSingleton(ChannelFactory.CreateJournal());
        services.AddSingleton(ChannelFactory.CreateAlert());
        services.AddSingleton(ChannelFactory.CreateWs());

        services.AddSingleton<ISignalRepository, SignalRepository>();

        services.AddSingleton<IOutcomeRepository>(
            sp => new OutcomeRepository(
                sp.GetRequiredService<SqliteConnectionFactory>()));
        services.AddSingleton<ITagRepository>(
            sp => new TagRepository(
                sp.GetRequiredService<SqliteConnectionFactory>()));
        services.AddSingleton<ISnapshotReadRepository>(
            sp => new SnapshotReadRepository(
                sp.GetRequiredService<SqliteConnectionFactory>()));

        services.AddSingleton<SignalBot.Core.Models.ILevelRepository>(
            sp => new SignalBot.Journal.LevelRepository(
                sp.GetRequiredService<SignalBot.Journal.Data.SqliteConnectionFactory>(),
                sp.GetRequiredService<SignalBot.Core.Time.IClock>()));
        services.AddSingleton<SignalBot.Levels.LevelManager>();

        services.AddSingleton<SignalBot.App.Web.MetricsRegistry>();

        // Checkpoint the WAL into signals.db on graceful shutdown (registered here,
        // before the pipeline's consumers, so its StopAsync runs after they drain).
        services.AddHostedService<SignalBot.App.Hosting.DbCheckpointHostedService>();
    }

    private static void ValidateConfig(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        ConfigValidation.Validate(cfg);
    }
}

using Microsoft.Extensions.Options;
using Serilog;
using SignalBot.Core.Config;
using SignalBot.Core.Time;
using SignalBot.Journal.Data;

namespace SignalBot.App;

public static class CompositionRoot
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.Host.UseSerilog((ctx, lc) =>
            lc.ReadFrom.Configuration(ctx.Configuration));

        RegisterConfig(builder);
        RegisterInfrastructure(builder.Services);

        builder.Services.AddControllers();

        var app = builder.Build();

        ValidateConfig(app);

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();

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
    }

    private static void ValidateConfig(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        ConfigValidation.Validate(cfg);
    }
}

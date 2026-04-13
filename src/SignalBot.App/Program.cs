using Serilog;
using SignalBot.App;
using SignalBot.Core.Time;
using SignalBot.Journal.Data;
using SignalBot.Levels;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var app = CompositionRoot.Build(args);

    var migrationRunner = app.Services.GetRequiredService<IMigrationRunner>();
    await migrationRunner.RunAsync();

    // Advance the event-driven clock to wall-clock time so ManualJsonLevelProvider
    // uses a non-default ValidFromUtc and the seed level is not filtered out.
    var edClock = (EventDrivenClock)app.Services.GetRequiredService<IClock>();
    edClock.Advance(DateTime.UtcNow);

    var levels = app.Services.GetRequiredService<ManualJsonLevelProvider>();
    await levels.LoadAsync(CancellationToken.None);

    Log.Information("GEX-L2 Signal Bot starting");
    await app.RunAsync();
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

return 0;

public partial class Program { }

using Serilog;
using SignalBot.App;
using SignalBot.Journal.Data;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var app = CompositionRoot.Build(args);

    var migrationRunner = app.Services.GetRequiredService<IMigrationRunner>();
    await migrationRunner.RunAsync();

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

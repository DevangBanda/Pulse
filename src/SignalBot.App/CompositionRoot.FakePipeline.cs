using System;
using System.Threading;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SignalBot.Absorption;
using SignalBot.App.Alerts;
using SignalBot.Core.Config;
using SignalBot.App.Hosting;
using SignalBot.App.Web;
using SignalBot.Core.Channels;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;

namespace SignalBot.App;

public static partial class CompositionRoot
{
    /// <summary>
    /// Registers the milestone 0.2 fake-feed end-to-end pipeline. The four channels,
    /// ISignalRepository, and EventDrivenClock are registered by RegisterInfrastructure;
    /// this method wires levels → fake adapter → processing loop → engine → consumers
    /// and the WebSocketHub. Adapter selection honors MarketData:Source ("fake"|"dtc").
    /// </summary>
    public static IServiceCollection AddFakeFeedPipeline(
        this IServiceCollection services, IConfiguration config)
    {
        var levelFile = config["Levels:FilePath"] ?? "config/manual-levels.json";
        var symbols = config.GetSection("MarketData:Symbols").Get<string[]>() ?? new[] { "ES" };
        var tickSize = config.GetValue<decimal?>("SignalEngine:TickSize") ?? 0.25m;
        var proximityTicks = config.GetValue<int?>("SignalEngine:ProximityTicks") ?? 12;
        var largeTradeSize = config.GetValue<int?>("SignalEngine:LargeTradeSize") ?? 400;
        var minFinalScore = config.GetValue<double?>("SignalEngine:MinFinalScore") ?? 7.5;
        var invalidationBufferTicks = config.GetValue<int?>("SignalEngine:InvalidationBufferTicks") ?? 8;

        // Levels module (file-based).
        services.AddSingleton<LevelValidator>();
        services.AddSingleton<LevelCache>();
        services.AddSingleton<ManualJsonLevelProvider>(sp => new ManualJsonLevelProvider(
            levelFile,
            sp.GetRequiredService<LevelCache>(),
            sp.GetRequiredService<LevelValidator>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ILogger<ManualJsonLevelProvider>>()));

        // AbsorptionEngine (M0.3) — real analytics engine; replaces AbsorptionEngineStub in SignalEngine (M0.5).
        services.AddSingleton(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            // Use the first instrument matching the primary symbol, or a default.
            var inst = cfg.Instruments.FirstOrDefault(i => i.Symbol == symbols[0])
                ?? new InstrumentConfig { Symbol = symbols[0], TickSize = tickSize, MaxDistanceTicks = 12 };
            var book = new OrderBook(inst.TickSize, depthLevels: 20);
            return new AbsorptionEngine(
                book,
                sp.GetRequiredService<IClock>(),
                cfg.Engine.Absorption,
                cfg.Engine.Liquidity,
                inst);
        });

        // Stub engine (replaced in 0.5 by AbsorptionEngine registered above).
        services.AddSingleton(sp => new AbsorptionEngineStub(
            sp.GetRequiredService<LevelCache>(),
            sp.GetRequiredService<IClock>(),
            tickSize, proximityTicks, largeTradeSize));
        services.AddSingleton<SignalScorerStub>();

        // WebSocket hub + alert sink.
        services.AddSingleton<WebSocketHub>();
        services.AddSingleton<LogOnlyAlertSink>();

        // SignalEngine with the SignalWsMessage factory (DTO carried in the frame).
        services.AddSingleton(sp =>
        {
            long wsSeq = 0;
            var journal = sp.GetRequiredService<Channel<JournalMsg>>();
            var alerts = sp.GetRequiredService<Channel<AlertMessage>>();
            var ws = sp.GetRequiredService<Channel<WsMessage>>();
            return new SignalEngine(
                sp.GetRequiredService<AbsorptionEngineStub>(),
                sp.GetRequiredService<SignalScorerStub>(),
                sp.GetRequiredService<IClock>(),
                journal.Writer, alerts.Writer, ws.Writer,
                s => new SignalWsMessage(Interlocked.Increment(ref wsSeq), SignalDto.From(s)),
                tickSize, minFinalScore, invalidationBufferTicks);
        });

        // Processing loop.
        services.AddSingleton(sp => new ProcessingLoop(
            sp.GetRequiredService<Channel<MarketDataEvent>>().Reader,
            (EventDrivenClock)sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<SignalEngine>()));

        // MarketData adapter selection (Foundation §Config: MarketData:Source = "fake"|"dtc").
        services.AddSingleton<IMarketDataAdapter>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            IMarketDataAdapter marketDataAdapter = cfg.MarketData.Source switch
            {
                "dtc" => new DtcMarketDataAdapter(
                    cfg.MarketData,
                    cfg.Instruments,
                    new TcpDtcConnection(),
                    new SignalBot.MarketData.Dtc.BackoffDelayScheduler(),
                    TimeProvider.System),
                _ => FakeMarketDataAdapter.ScriptedBuyersNotRewarded(symbols[0], 6425.00m),
            };
            return marketDataAdapter;
        });

        // Journal writer + the three consumer services + adapter host.
        services.AddSingleton(sp => new SignalBot.Journal.JournalWriter(
            sp.GetRequiredService<Channel<JournalMsg>>().Reader,
            sp.GetRequiredService<ISignalRepository>(),
            sp.GetRequiredService<ILogger<SignalBot.Journal.JournalWriter>>()));

        services.AddHostedService(sp =>
            new JournalConsumerHostedService(
                sp.GetRequiredService<SignalBot.Journal.JournalWriter>()));

        services.AddHostedService(sp =>
            new AlertConsumerHostedService(
                sp.GetRequiredService<Channel<AlertMessage>>().Reader,
                sp.GetRequiredService<LogOnlyAlertSink>()));

        services.AddHostedService(sp =>
            new WsConsumerHostedService(
                sp.GetRequiredService<Channel<WsMessage>>().Reader,
                sp.GetRequiredService<WebSocketHub>()));

        services.AddHostedService(sp =>
            new AdapterHostedService(
                sp.GetRequiredService<IMarketDataAdapter>(),
                sp.GetRequiredService<Channel<MarketDataEvent>>(),
                sp.GetRequiredService<ProcessingLoop>(),
                symbols,
                sp.GetRequiredService<ILogger<AdapterHostedService>>()));

        return services;
    }
}

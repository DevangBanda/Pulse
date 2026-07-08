using System;
using System.Threading;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SignalBot.Absorption;
using SignalBot.App.Alerts;
using SignalBot.App.Hosting;
using SignalBot.App.Tui;
using SignalBot.App.Web;
using SignalBot.Core.Channels;
using SignalBot.Core.Config;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;
using Spectre.Console;

namespace SignalBot.App;

public static partial class CompositionRoot
{
    /// <summary>
    /// Registers the M0.5 pipeline. The four channels, ISignalRepository, and
    /// EventDrivenClock are registered by RegisterInfrastructure; this method wires
    /// levels → adapter → processing loop → engine (real M0.5) → consumers
    /// and the WebSocketHub. Adapter selection honors MarketData:Source
    /// ("fake"|"dtc").
    /// </summary>
    public static IServiceCollection AddFakeFeedPipeline(
        this IServiceCollection services, IConfiguration config)
    {
        var levelFile = config["Levels:FilePath"] ?? "config/manual-levels.json";
        var symbols = config.GetSection("MarketData:Symbols").Get<string[]>() ?? new[] { "ES" };

        bool tuiEnabled = config.GetValue<bool>("SignalBot:Tui:Enabled");

        // Levels module (file-based).
        services.AddSingleton<LevelValidator>();
        services.AddSingleton<LevelCache>();
        services.AddSingleton<ManualJsonLevelProvider>(sp => new ManualJsonLevelProvider(
            levelFile,
            sp.GetRequiredService<LevelCache>(),
            sp.GetRequiredService<LevelValidator>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ILogger<ManualJsonLevelProvider>>()));

        // AbsorptionEngine (M0.3) — real analytics engine.
        services.AddSingleton<OrderBook>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            var inst = cfg.Instruments.Count > 0
                ? cfg.Instruments[0]
                : new InstrumentConfig { Symbol = symbols[0], TickSize = 0.25m, MaxDistanceTicks = 12 };
            return new OrderBook(inst.TickSize, depthLevels: 20);
        });

        services.AddSingleton<AbsorptionEngine>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            var inst = cfg.Instruments.Count > 0
                ? cfg.Instruments[0]
                : new InstrumentConfig { Symbol = symbols[0], TickSize = 0.25m, MaxDistanceTicks = 12 };
            return new AbsorptionEngine(
                sp.GetRequiredService<OrderBook>(),
                sp.GetRequiredService<IClock>(),
                cfg.Engine.Absorption,
                cfg.Engine.Liquidity,
                inst);
        });

        // Null snapshot repository (M0.5; real SQLite impl in M0.6+).
        services.AddSingleton<ISnapshotRepository, NullSnapshotRepository>();

        // WebSocket hub.
        services.AddSingleton<WebSocketHub>();

        // Alert sinks: LogOnly always runs (structured log); Desktop + Sound gated by config.
        services.AddSingleton<SignalBot.App.Alerts.LogOnlyAlertSink>();
        services.AddSingleton<SignalBot.Alerts.AlertFormatter>();
        services.AddSingleton<System.Collections.Generic.IReadOnlyList<SignalBot.Alerts.IAlertSink>>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>().Alerts;
            var log = sp.GetRequiredService<Serilog.ILogger>();
            var sinks = new System.Collections.Generic.List<SignalBot.Alerts.IAlertSink>
            {
                // LogOnly is always registered so every alert appears in structured logs.
                sp.GetRequiredService<SignalBot.App.Alerts.LogOnlyAlertSink>()
            };
            if (cfg.Desktop) sinks.Add(new SignalBot.Alerts.DesktopNotificationSink(log));
            if (cfg.Sound) sinks.Add(new SignalBot.Alerts.SoundSink(
                string.IsNullOrWhiteSpace(cfg.SoundPath) ? null : cfg.SoundPath, log));
            var tuiFeed = sp.GetService<SignalFeed>();
            if (tuiFeed is not null) sinks.Add(new TuiAlertSink(tuiFeed));
            return sinks;
        });
        services.AddSingleton<SignalBot.Alerts.AlertDispatcher>();

        // Build the SignalEngineConfig for the M0.5 engine from AppConfig.
        services.AddSingleton<SignalEngineConfig>(sp =>
        {
            var cfg = sp.GetRequiredService<AppConfig>();
            var instrDict = new Dictionary<string, InstrumentConfig>();
            foreach (var inst in cfg.Instruments)
                instrDict[inst.Symbol] = inst;

            return new SignalEngineConfig
            {
                Absorption   = cfg.Engine.Absorption,
                Liquidity    = cfg.Engine.Liquidity,
                Filter       = cfg.Engine.Filter,
                Thresholds   = cfg.Engine.Thresholds,
                LevelsFilter = cfg.Engine.LevelsFilter.MaxDistanceTicks.Count > 0
                                   ? cfg.Engine.LevelsFilter
                                   : cfg.Engine.Filter,
                Instruments  = instrDict,
                TimezoneId   = cfg.TimezoneId,
            };
        });

        // Real M0.5 SignalEngine.
        services.AddSingleton<SignalEngine>(sp =>
        {
            var journal = sp.GetRequiredService<Channel<JournalMsg>>();
            var alerts  = sp.GetRequiredService<Channel<AlertMessage>>();
            var ws      = sp.GetRequiredService<Channel<WsMessage>>();
            var adapter = sp.GetRequiredService<IMarketDataAdapter>();

            return new SignalEngine(
                sp.GetRequiredService<IClock>(),
                sp.GetRequiredService<OrderBook>(),
                sp.GetRequiredService<AbsorptionEngine>(),
                sp.GetRequiredService<LevelCache>(),
                new LevelProximityTrigger(),
                new AbsoluteThresholdFeatureSource(),
                new SignalScorer(),
                new CooldownFilter(),
                new DailyCapFilter(),
                new HealthGate(),
                new SignalReferenceCalculator(),
                new OutcomeTracker(sp.GetRequiredService<ISnapshotRepository>(),
                    sp.GetRequiredService<IClock>()),
                sp.GetRequiredService<SignalEngineConfig>(),
                journal.Writer, alerts.Writer, ws.Writer,
                () => adapter.Health);
        });

        // Processing loop.
        services.AddSingleton<ProcessingLoop>(sp => new ProcessingLoop(
            sp.GetRequiredService<Channel<MarketDataEvent>>().Reader,
            (EventDrivenClock)sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<SignalEngine>(),
            uiPublisher: sp.GetService<UiSnapshotPublisher>()));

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
                _ => FakeMarketDataAdapter.ScriptedBuyersNotRewarded(symbols[0], 6425.00m, DateTime.UtcNow),
            };
            return marketDataAdapter;
        });

        // Journal writer + the three consumer services + adapter host.
        services.AddSingleton<JournalWriter>(sp => new JournalWriter(
            sp.GetRequiredService<Channel<JournalMsg>>().Reader,
            sp.GetRequiredService<ISignalRepository>(),
            sp.GetRequiredService<ILogger<JournalWriter>>()));

        services.AddHostedService(sp =>
            new JournalConsumerHostedService(
                sp.GetRequiredService<JournalWriter>()));

        services.AddHostedService(sp =>
            new AlertConsumerHostedService(
                sp.GetRequiredService<Channel<AlertMessage>>().Reader,
                sp.GetRequiredService<SignalBot.Alerts.AlertDispatcher>()));

        services.AddHostedService(sp =>
            new WsConsumerHostedService(
                sp.GetRequiredService<Channel<WsMessage>>().Reader,
                sp.GetRequiredService<WebSocketHub>(),
                sp.GetRequiredService<MetricsRegistry>()));

        services.AddHostedService(sp =>
            new AdapterHostedService(
                sp.GetRequiredService<IMarketDataAdapter>(),
                sp.GetRequiredService<Channel<MarketDataEvent>>(),
                sp.GetRequiredService<ProcessingLoop>(),
                symbols,
                sp.GetRequiredService<ILogger<AdapterHostedService>>()));

        if (tuiEnabled)
        {
            services.AddSingleton(_ => Channel.CreateBounded<UiSnapshot>(
                new BoundedChannelOptions(1)
                {
                    FullMode = BoundedChannelFullMode.DropOldest,
                    SingleReader = true,
                    SingleWriter = true,
                }));

            services.AddSingleton<UiStateAggregator>(sp =>
            {
                var cfg = sp.GetRequiredService<AppConfig>();
                var inst = cfg.Instruments.Count > 0 ? cfg.Instruments[0] : null;
                string sym = cfg.Tui.Symbol ?? inst?.Symbol ?? symbols[0];
                decimal tick = inst?.TickSize ?? 0.25m;
                return new UiStateAggregator(sym, tick, cfg.Tui.DepthLevels, cfg.Tui.RecentTrades);
            });

            services.AddSingleton<SignalFeed>(sp =>
                new SignalFeed(sp.GetRequiredService<AppConfig>().Tui.RecentSignals));

            services.AddSingleton<UiSnapshotPublisher>(sp => new UiSnapshotPublisher(
                sp.GetRequiredService<UiStateAggregator>(),
                sp.GetRequiredService<Channel<UiSnapshot>>().Writer,
                sp.GetRequiredService<AppConfig>().Tui.SnapshotThrottleMs));

            services.AddSingleton<TuiRenderer>();

            services.AddHostedService(sp => new TuiHostedService(
                sp.GetRequiredService<Channel<UiSnapshot>>().Reader,
                sp.GetRequiredService<SignalFeed>(),
                sp.GetRequiredService<TuiRenderer>(),
                AnsiConsole.Console,
                Serilog.Log.Logger,
                sp.GetRequiredService<AppConfig>().Tui.RefreshHz,
                System.Console.IsOutputRedirected));
        }

        return services;
    }

    /// <summary>
    /// No-op snapshot repository for M0.5 (SQLite impl in M0.6+).
    /// </summary>
    private sealed class NullSnapshotRepository : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot snapshot, CancellationToken ct) => Task.CompletedTask;
    }
}

using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SignalBot.App.Web.Dtos;
using SignalBot.Core.Config;
using SignalBot.Core.Models;

namespace SignalBot.App.Web;

public static class HealthApi
{
    public static IEndpointRouteBuilder MapHealthApi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/metrics", (MetricsRegistry metrics) =>
            Results.Ok(MetricsDto.From(metrics.Snapshot())));

        app.MapGet("/api/health", (IMarketDataAdapter adapter, AppConfig cfg) =>
            Results.Ok(BuildHealth(adapter, cfg)));

        // Bare aliases (06 §3) for an external supervisor / liveness probe.
        app.MapGet("/metrics", (MetricsRegistry metrics) =>
            Results.Ok(MetricsDto.From(metrics.Snapshot())));

        app.MapGet("/health", (IMarketDataAdapter adapter, AppConfig cfg) =>
        {
            var dto = BuildHealth(adapter, cfg);
            return dto.Healthy ? Results.Ok(dto) : Results.Json(dto, statusCode: 503);
        });

        return app;
    }

    private static HealthDto BuildHealth(IMarketDataAdapter adapter, AppConfig cfg)
    {
        // Build per-symbol map from configured instruments (fallback to "ES" if none).
        // The adapter tracks a single health state shared across all subscribed symbols.
        var symbols = new Dictionary<string, string>();
        if (cfg.Instruments.Count > 0)
        {
            foreach (var inst in cfg.Instruments)
                symbols[inst.Symbol] = adapter.Health.ToString();
        }
        else
        {
            symbols["ES"] = adapter.Health.ToString();
        }

        // Healthy iff at least one symbol is tracked and all are Connected (06 §3).
        var stateName = adapter.Health.ToString();
        bool healthy = symbols.Count > 0 && stateName == nameof(SignalBot.Core.Enums.FeedHealthState.Connected);

        return new HealthDto(symbols, healthy);
    }
}

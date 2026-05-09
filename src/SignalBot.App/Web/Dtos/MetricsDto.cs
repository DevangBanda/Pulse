using System.Collections.Generic;

namespace SignalBot.App.Web.Dtos;

public sealed record MetricsDto(
    IReadOnlyDictionary<string, double> FeedEventsPerSec,
    IReadOnlyDictionary<string, int> ChannelDepths,
    IReadOnlyDictionary<string, long> SignalsEmittedTotal,
    IReadOnlyDictionary<string, long> SignalsSuppressedTotal,
    double ProcessingLatencyP50Ms,
    double ProcessingLatencyP99Ms,
    long ReconnectsTotal,
    long AlertDroppedTotal,
    long WsDroppedTotal,
    long InputOverloadTotal)
{
    public static MetricsDto From(MetricsSnapshot s) => new(
        s.FeedEventsPerSec, s.ChannelDepths, s.SignalsEmittedTotal, s.SignalsSuppressedTotal,
        s.ProcessingLatencyP50Ms, s.ProcessingLatencyP99Ms, s.ReconnectsTotal,
        s.AlertDroppedTotal, s.WsDroppedTotal, s.InputOverloadTotal);
}

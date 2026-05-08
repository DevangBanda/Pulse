using System;
using System.Linq;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SignalBot.App.Web.Dtos;
using SignalBot.Core.Time;
using SignalBot.Journal;

namespace SignalBot.App.Web;

public static class SignalsApi
{
    public static IEndpointRouteBuilder MapSignalsApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/signals");

        // GET /api/signals/{id}  — full detail: signal + outcome + snapshots + tags
        group.MapGet("/{id}", async (string id, ISignalRepository signals,
            ISnapshotReadRepository snaps, ITagRepository tags, CancellationToken ct) =>
        {
            if (!Guid.TryParse(id, out var guid)) return Results.NotFound();

            var row = await signals.GetAsync(guid, ct);
            if (row is null) return Results.NotFound();

            var signalDto = SignalDto.From(row);
            var outcome   = await snaps.GetOutcomeAsync(guid, ct);
            var snapList  = await snaps.ListForSignalAsync(guid, ct);
            var tagList   = await tags.ListAsync(guid, ct);

            var detail = new SignalDetailDto(
                signalDto,
                outcome is null ? null : OutcomeDto.From(outcome),
                snapList.Select(s => new SnapshotDto(
                    s.SnapshotType,
                    s.JsonPayload,
                    s.FeedTimeUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
                )).ToList(),
                tagList);

            return Results.Ok(detail);
        });

        // PUT /api/signals/{id}/outcome  — upsert the 1:1 outcome for this signal
        group.MapPut("/{id}/outcome", async (string id, OutcomeDto dto,
            ISignalRepository signals, IOutcomeRepository outcomes, IClock clock, CancellationToken ct) =>
        {
            if (!Guid.TryParse(id, out var guid)) return Results.NotFound();
            if (await signals.GetAsync(guid, ct) is null) return Results.NotFound();

            await outcomes.UpsertAsync(dto.ToDomain(guid, clock), ct);
            return Results.Ok();
        });

        // POST /api/signals/{id}/tags  — append a tag (duplicates silently ignored)
        group.MapPost("/{id}/tags", async (string id, TagRequest req,
            ISignalRepository signals, ITagRepository tags, IClock clock, CancellationToken ct) =>
        {
            if (!Guid.TryParse(id, out var guid)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Tag))
                return Results.BadRequest(new { errors = new[] { "tag is required" } });
            if (await signals.GetAsync(guid, ct) is null) return Results.NotFound();

            await tags.AddAsync(guid, req.Tag.Trim(), clock.UtcNow, ct);
            return Results.Created($"/api/signals/{guid}/tags", new { tag = req.Tag.Trim() });
        });

        return app;
    }

    /// <summary>Request body for POST /api/signals/{id}/tags.</summary>
    public sealed record TagRequest(string Tag);
}

using System;
using System.Linq;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SignalBot.App.Web.Dtos;
using SignalBot.Core.Time;
using SignalBot.Levels;

namespace SignalBot.App.Web;

public static class LevelsApi
{
    public static IEndpointRouteBuilder MapLevelsApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/levels");

        group.MapGet("", async (string? symbol, bool? active, LevelManager mgr, CancellationToken ct) =>
        {
            var levels = await mgr.ListAsync(symbol, activeOnly: active ?? true, ct);
            return Results.Ok(levels.Select(LevelDto.From));
        });

        group.MapPost("", async (LevelDto dto, LevelManager mgr, IClock clock, CancellationToken ct) =>
        {
            var domain = dto.ToDomain(Guid.NewGuid(), clock);
            var errors = await mgr.CreateAsync(domain, ct);
            if (errors.Count > 0) return Results.BadRequest(new { errors });
            return Results.Created($"/api/levels/{domain.Id}", LevelDto.From(domain));
        });

        group.MapPut("/{id}", async (string id, LevelDto dto, LevelManager mgr, IClock clock, CancellationToken ct) =>
        {
            if (!Guid.TryParse(id, out var guid)) return Results.BadRequest(new { errors = new[] { "id must be a GUID" } });
            var domain = dto.ToDomain(guid, clock);
            var errors = await mgr.UpdateAsync(domain, ct);
            if (errors.Count == 1 && errors[0] == "Not found") return Results.NotFound();
            if (errors.Count > 0) return Results.BadRequest(new { errors });
            return Results.Ok(LevelDto.From(domain));
        });

        group.MapDelete("/{id}", async (string id, LevelManager mgr, IClock clock, CancellationToken ct) =>
        {
            if (!Guid.TryParse(id, out var guid)) return Results.BadRequest(new { errors = new[] { "id must be a GUID" } });
            var found = await mgr.DeleteAsync(guid, clock.UtcNow, ct);
            if (!found) return Results.NotFound();
            return Results.NoContent();
        });

        return app;
    }
}

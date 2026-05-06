using System.Collections.Generic;
using SignalBot.App.Web;

namespace SignalBot.App.Web.Dtos;

/// <summary>Wire DTO for a market snapshot (snapshot_type + json payload + feed time).</summary>
public sealed record SnapshotDto(string SnapshotType, string JsonPayload, string FeedTimeUtc);

/// <summary>
/// Detail payload for GET /api/signals/{id}: the decision-time signal plus the
/// later (outcome/snapshot/tag) annotations. Outcome may be null until graded.
/// </summary>
public sealed record SignalDetailDto(
    SignalDto Signal,
    OutcomeDto? Outcome,
    IReadOnlyList<SnapshotDto> Snapshots,
    IReadOnlyList<string> Tags);

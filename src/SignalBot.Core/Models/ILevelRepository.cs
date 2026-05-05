using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SignalBot.Core.Models;

/// <summary>
/// Persistence contract for <see cref="OptionsLevel"/> entries stored in manual_levels.
/// Implementations live in SignalBot.Journal to keep Core free of data-access concerns.
/// </summary>
public interface ILevelRepository
{
    /// <summary>
    /// Returns levels filtered by symbol and/or active status.
    /// Passing <c>symbol = null</c> returns levels for all instruments.
    /// When <c>activeOnly = true</c>, rows with a non-null <c>valid_until_utc</c> are excluded.
    /// </summary>
    Task<IReadOnlyList<OptionsLevel>> ListAsync(string? symbol, bool activeOnly, CancellationToken ct);

    /// <summary>Inserts a new level row. Returns the persisted <see cref="OptionsLevel.Id"/>.</summary>
    Task<Guid> CreateAsync(OptionsLevel l, CancellationToken ct);

    /// <summary>
    /// Updates all mutable fields of an existing level row, matched by <see cref="OptionsLevel.Id"/>.
    /// Returns <c>true</c> if the row was found and updated; <c>false</c> if no row matched the id.
    /// </summary>
    Task<bool> UpdateAsync(OptionsLevel l, CancellationToken ct);

    /// <summary>
    /// Soft-deletes a level by setting <c>valid_until_utc</c> to <paramref name="validUntilUtc"/>.
    /// The row is then excluded from <c>activeOnly</c> queries.
    /// Returns <c>true</c> if the row was found and soft-deleted; <c>false</c> if no row matched the id.
    /// </summary>
    Task<bool> SoftDeleteAsync(Guid id, DateTime validUntilUtc, CancellationToken ct);
}

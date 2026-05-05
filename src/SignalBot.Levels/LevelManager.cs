using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SignalBot.Core.Models;

namespace SignalBot.Levels;

// Reconciles a dashboard CRUD write into the in-memory LevelCache:
// validates (server-authoritative), persists via ILevelRepository, then
// refreshes the cache from the DB so live signal evaluation sees the change.
public sealed class LevelManager
{
    private readonly ILevelRepository _repo;
    private readonly LevelCache _cache;
    private readonly LevelValidator _validator;

    public LevelManager(ILevelRepository repo, LevelCache cache, LevelValidator validator)
    {
        _repo      = repo;
        _cache     = cache;
        _validator = validator;
    }

    public Task<IReadOnlyList<OptionsLevel>> ListAsync(string? symbol, bool activeOnly, CancellationToken ct) =>
        _repo.ListAsync(symbol, activeOnly, ct);

    public async Task<IReadOnlyList<string>> CreateAsync(OptionsLevel l, CancellationToken ct)
    {
        var errors = _validator.Validate(l);
        if (errors.Count > 0) return errors;

        await _repo.CreateAsync(l, ct);
        await RefreshCacheAsync(ct);
        return Array.Empty<string>();
    }

    public async Task<IReadOnlyList<string>> UpdateAsync(OptionsLevel l, CancellationToken ct)
    {
        var errors = _validator.Validate(l);
        if (errors.Count > 0) return errors;

        var found = await _repo.UpdateAsync(l, ct);
        if (!found) return new[] { "Not found" };
        await RefreshCacheAsync(ct);
        return Array.Empty<string>();
    }

    /// <summary>
    /// Soft-deletes a level. Returns <c>true</c> if the row existed and was deleted;
    /// <c>false</c> if the id was not found.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, DateTime validUntilUtc, CancellationToken ct)
    {
        var found = await _repo.SoftDeleteAsync(id, validUntilUtc, ct);
        if (found) await RefreshCacheAsync(ct);
        return found;
    }

    private async Task RefreshCacheAsync(CancellationToken ct)
    {
        var active = await _repo.ListAsync(symbol: null, activeOnly: true, ct);
        _cache.Replace(active);
    }
}

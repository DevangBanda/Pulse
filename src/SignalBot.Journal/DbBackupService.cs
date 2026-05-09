using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SignalBot.Journal;

// Copy-on-start backup of the SQLite DB (05 §6, 06 §7). Runs once at startup,
// BEFORE the engine opens the DB for writing, so the copy is a clean point-in-time
// file. Retention prunes the oldest backups. nowUtc is passed in (host wall-clock)
// so the method itself is pure and unit-testable.
public static class DbBackupService
{
    public static string? BackupOnStart(string dbPath, string backupDir, int retentionCount, DateTime nowUtc)
    {
        if (!File.Exists(dbPath)) return null;

        Directory.CreateDirectory(backupDir);

        var stamp = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)
            .ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var target = Path.Combine(backupDir, $"signals-{stamp}.db");

        // If two starts land in the same second, disambiguate.
        if (File.Exists(target))
            target = Path.Combine(backupDir, $"signals-{stamp}-{Guid.NewGuid():N}.db");

        File.Copy(dbPath, target, overwrite: false);

        Prune(backupDir, retentionCount);
        return target;
    }

    private static void Prune(string backupDir, int retentionCount)
    {
        if (retentionCount <= 0) return;

        var files = Directory.GetFiles(backupDir, "signals-*.db")
            .OrderByDescending(f => f, StringComparer.Ordinal) // timestamped name sorts chronologically
            .ToList();

        foreach (var stale in files.Skip(retentionCount))
        {
            try { File.Delete(stale); } catch { /* best effort; a locked file is skipped */ }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.UnitTests.Journal;

public sealed class DbBackupServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"sbbak-{Guid.NewGuid():N}");

    public DbBackupServiceTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void BackupOnStart_copies_db_to_timestamped_file()
    {
        var dbPath = Path.Combine(_root, "signals.db");
        File.WriteAllText(dbPath, "DBDATA");
        var backupDir = Path.Combine(_root, "backups");

        var created = DbBackupService.BackupOnStart(dbPath, backupDir, retentionCount: 5,
            nowUtc: new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc));

        created.Should().NotBeNull();
        File.Exists(created!).Should().BeTrue();
        File.ReadAllText(created!).Should().Be("DBDATA");
    }

    [Fact]
    public void BackupOnStart_returns_null_when_db_missing()
    {
        var created = DbBackupService.BackupOnStart(
            Path.Combine(_root, "nope.db"), Path.Combine(_root, "backups"),
            retentionCount: 5, nowUtc: DateTime.UtcNow);
        created.Should().BeNull();
    }

    [Fact]
    public void BackupOnStart_prunes_oldest_beyond_retention()
    {
        var dbPath = Path.Combine(_root, "signals.db");
        File.WriteAllText(dbPath, "DBDATA");
        var backupDir = Path.Combine(_root, "backups");

        // Create 5 backups at increasing timestamps, retention = 3.
        for (int i = 0; i < 5; i++)
        {
            DbBackupService.BackupOnStart(dbPath, backupDir, retentionCount: 3,
                nowUtc: new DateTime(2026, 6, 28, 13, 0, i, DateTimeKind.Utc));
        }

        var remaining = Directory.GetFiles(backupDir, "signals-*.db");
        remaining.Length.Should().Be(3, "retention keeps only the newest N");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }
}

using CrashDoctor.Core.Models;
using CrashDoctor.Recorder;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CrashDoctor.Tests.Recorder;

public sealed class SqliteTelemetryStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "CrashDoctorRecorder_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task AppendAndQueryRange_ReturnsSamplesAndPrunesOldRows()
    {
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "blackbox.db");
        await using var store = new SqliteTelemetryStore(dbPath, retentionHours: 24, maxSizeMb: 50);
        await store.InitializeAsync(CancellationToken.None);

        var now = DateTimeOffset.UtcNow;
        var oldSample = new TelemetrySample(now.AddHours(-30), 50, 30, 10, 40, 45, 20, 5, 45, 12.01, 5.01, 3.31, null, true, []);
        var recentSample = new TelemetrySample(now.AddMinutes(-2), 75, 90, 60, 70, 84, 210, 95, 68, 11.82, 4.98, 3.30, 11.85, true, []);

        await store.AppendAsync(oldSample, CancellationToken.None);
        await store.AppendAsync(recentSample, CancellationToken.None);
        await store.PruneAsync(CancellationToken.None);

        var rows = await store.QueryRangeAsync(now.AddHours(-48), now.AddMinutes(1), CancellationToken.None);
        Assert.Single(rows);
        Assert.Equal(11.82, rows[0].Rail12V);
        Assert.True(rows[0].HasAtxVoltageCoverage);
    }

    [Fact]
    public async Task Initialize_CorruptedDatabase_QuarantinesFileAndCreatesCleanDatabase()
    {
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "blackbox.db");
        await File.WriteAllBytesAsync(dbPath, System.Text.Encoding.ASCII.GetBytes("NOT A SQLITE DATABASE - CORRUPTED POWER LOSS"));

        await using var store = new SqliteTelemetryStore(dbPath);
        await store.InitializeAsync(CancellationToken.None);

        var quarantineDir = Path.Combine(_tempDir, "quarantine");
        Assert.True(Directory.Exists(quarantineDir));
        Assert.NotEmpty(Directory.GetFiles(quarantineDir, "*_corrupt.db"));
        Assert.True(store.RecoveredFromCorruption);

        var sample = new TelemetrySample(DateTimeOffset.UtcNow, 55, 40, 20, 45, 52, 30, 10, 48, 12.0, 5.0, 3.3, null, true, []);
        await store.AppendAsync(sample, CancellationToken.None);
        var rows = await store.QueryRangeAsync(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5), CancellationToken.None);
        Assert.Single(rows);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}

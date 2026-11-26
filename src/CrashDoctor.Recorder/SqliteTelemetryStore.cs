using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;
using Microsoft.Data.Sqlite;

namespace CrashDoctor.Recorder;

public sealed class SqliteTelemetryStore(
    string databasePath,
    int retentionHours = 48,
    int maxSizeMb = 150) : ITelemetryStore, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SqliteConnection? _connection;

    public string DatabasePath { get; } = databasePath;
    public bool RecoveredFromCorruption { get; private set; }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var dir = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            try
            {
                await OpenAndVerifyAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is SqliteException or InvalidDataException)
            {
                await CloseConnectionInternalAsync();
                QuarantineCorruptFiles();
                RecoveredFromCorruption = true;
                await OpenAndVerifyAsync(cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task OpenAndVerifyAsync(CancellationToken ct)
    {
        var connStr = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true
        }.ToString();

        _connection = new SqliteConnection(connStr);
        await _connection.OpenAsync(ct);

        await using (var pragmaCmd = _connection.CreateCommand())
        {
            pragmaCmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;";
            await pragmaCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var checkCmd = _connection.CreateCommand())
        {
            checkCmd.CommandText = "PRAGMA quick_check;";
            var checkResult = (await checkCmd.ExecuteScalarAsync(ct))?.ToString();
            if (!string.Equals(checkResult, "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SQLite quick_check falhou: {checkResult}");
        }

        await using var ddlCmd = _connection.CreateCommand();
        ddlCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS telemetry_samples (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc_ticks INTEGER NOT NULL,
                cpu_temp_c REAL NULL,
                cpu_power_w REAL NULL,
                cpu_load_pct REAL NULL,
                gpu_edge_temp_c REAL NULL,
                gpu_hotspot_temp_c REAL NULL,
                gpu_power_w REAL NULL,
                gpu_load_pct REAL NULL,
                vrm_temp_c REAL NULL,
                rail_12v REAL NULL,
                rail_5v REAL NULL,
                rail_3v3 REAL NULL,
                gpu_input_12v REAL NULL,
                has_atx_coverage INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_telemetry_ts ON telemetry_samples(timestamp_utc_ticks);
            """;
        await ddlCmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AppendAsync(TelemetrySample sample, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            EnsureInitialized();
            await using var cmd = _connection!.CreateCommand();
            cmd.CommandText = """
                INSERT INTO telemetry_samples (
                    timestamp_utc_ticks, cpu_temp_c, cpu_power_w, cpu_load_pct,
                    gpu_edge_temp_c, gpu_hotspot_temp_c, gpu_power_w, gpu_load_pct,
                    vrm_temp_c, rail_12v, rail_5v, rail_3v3, gpu_input_12v, has_atx_coverage
                ) VALUES (
                    $ts, $ct, $cp, $cl, $ge, $gh, $gp, $gl, $vt, $r12, $r5, $r33, $g12, $atx
                );
                """;
            cmd.Parameters.AddWithValue("$ts", sample.TimestampUtc.UtcTicks);
            cmd.Parameters.AddWithValue("$ct", (object?)sample.CpuTempC ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$cp", (object?)sample.CpuPowerW ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$cl", (object?)sample.CpuLoadPercent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ge", (object?)sample.GpuEdgeTempC ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$gh", (object?)sample.GpuHotspotTempC ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$gp", (object?)sample.GpuPowerW ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$gl", (object?)sample.GpuLoadPercent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$vt", (object?)sample.VrmTempC ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$r12", (object?)sample.Rail12V ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$r5", (object?)sample.Rail5V ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$r33", (object?)sample.Rail3V3 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$g12", (object?)sample.GpuInput12V ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$atx", sample.HasAtxVoltageCoverage ? 1 : 0);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<TelemetrySample>> QueryRangeAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            EnsureInitialized();
            var list = new List<TelemetrySample>();
            await using var cmd = _connection!.CreateCommand();
            cmd.CommandText = """
                SELECT timestamp_utc_ticks, cpu_temp_c, cpu_power_w, cpu_load_pct,
                       gpu_edge_temp_c, gpu_hotspot_temp_c, gpu_power_w, gpu_load_pct,
                       vrm_temp_c, rail_12v, rail_5v, rail_3v3, gpu_input_12v, has_atx_coverage
                FROM telemetry_samples
                WHERE timestamp_utc_ticks >= $from AND timestamp_utc_ticks <= $to
                ORDER BY timestamp_utc_ticks ASC;
                """;
            cmd.Parameters.AddWithValue("$from", fromUtc.UtcTicks);
            cmd.Parameters.AddWithValue("$to", toUtc.UtcTicks);

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                list.Add(new TelemetrySample(
                    TimestampUtc: new DateTimeOffset(reader.GetInt64(0), TimeSpan.Zero),
                    CpuTempC: ReadNullableDouble(reader, 1),
                    CpuPowerW: ReadNullableDouble(reader, 2),
                    CpuLoadPercent: ReadNullableDouble(reader, 3),
                    GpuEdgeTempC: ReadNullableDouble(reader, 4),
                    GpuHotspotTempC: ReadNullableDouble(reader, 5),
                    GpuPowerW: ReadNullableDouble(reader, 6),
                    GpuLoadPercent: ReadNullableDouble(reader, 7),
                    VrmTempC: ReadNullableDouble(reader, 8),
                    Rail12V: ReadNullableDouble(reader, 9),
                    Rail5V: ReadNullableDouble(reader, 10),
                    Rail3V3: ReadNullableDouble(reader, 11),
                    GpuInput12V: ReadNullableDouble(reader, 12),
                    HasAtxVoltageCoverage: reader.GetInt32(13) == 1,
                    RawReadings: []));
            }

            return list;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PruneAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            EnsureInitialized();
            var cutoffTicks = DateTimeOffset.UtcNow.AddHours(-Math.Max(1, retentionHours)).UtcTicks;

            await using (var delCmd = _connection!.CreateCommand())
            {
                delCmd.CommandText = "DELETE FROM telemetry_samples WHERE timestamp_utc_ticks < $cutoff;";
                delCmd.Parameters.AddWithValue("$cutoff", cutoffTicks);
                await delCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            var maxBytes = Math.Max(10L, maxSizeMb) * 1024L * 1024L;
            var fileLen = File.Exists(DatabasePath) ? new FileInfo(DatabasePath).Length : 0;
            if (fileLen > maxBytes)
            {
                await using var trimCmd = _connection!.CreateCommand();
                trimCmd.CommandText = """
                    DELETE FROM telemetry_samples
                    WHERE id IN (
                        SELECT id FROM telemetry_samples ORDER BY timestamp_utc_ticks ASC LIMIT 5000
                    );
                    """;
                await trimCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await using var ckptCmd = _connection!.CreateCommand();
            ckptCmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            await ckptCmd.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void QuarantineCorruptFiles()
    {
        var dir = Path.GetDirectoryName(DatabasePath) ?? AppContext.BaseDirectory;
        var quarantineDir = Path.Combine(dir, "quarantine");
        Directory.CreateDirectory(quarantineDir);

        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmssfff");
        TryMoveIfExists(DatabasePath, Path.Combine(quarantineDir, $"{stamp}_corrupt.db"));
        TryMoveIfExists(DatabasePath + "-wal", Path.Combine(quarantineDir, $"{stamp}_corrupt.db-wal"));
        TryMoveIfExists(DatabasePath + "-shm", Path.Combine(quarantineDir, $"{stamp}_corrupt.db-shm"));
    }

    private static void TryMoveIfExists(string source, string dest)
    {
        if (File.Exists(source))
            File.Move(source, dest, overwrite: true);
    }

    private static double? ReadNullableDouble(SqliteDataReader r, int idx)
        => r.IsDBNull(idx) ? null : r.GetDouble(idx);

    private void EnsureInitialized()
    {
        if (_connection is null)
            throw new InvalidOperationException("SqliteTelemetryStore nao foi inicializado.");
    }

    private async Task CloseConnectionInternalAsync()
    {
        if (_connection is not null)
        {
            await _connection.CloseAsync();
            await _connection.DisposeAsync();
            _connection = null;
        }
        SqliteConnection.ClearAllPools();
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await CloseConnectionInternalAsync();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }
}

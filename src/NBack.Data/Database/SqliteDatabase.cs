using Microsoft.Data.Sqlite;

namespace NBack.Data.Database;

/// <summary>
/// Administra la conexión SQLite y las migraciones versionadas (PRAGMA user_version).
/// Soporta archivos en disco (producción) y bases compartidas en memoria (pruebas).
/// </summary>
public sealed class SqliteDatabase : IAsyncDisposable
{
    public const int CurrentSchemaVersion = 2;

    private readonly string _connectionString;
    private readonly bool _isInMemory;
    private SqliteConnection? _keepAliveConnection;

    public SqliteDatabase(string databasePathOrConnectionString, bool isRawConnectionString = false)
    {
        if (isRawConnectionString)
        {
            _connectionString = databasePathOrConnectionString;
            _isInMemory = databasePathOrConnectionString.Contains(":memory:", StringComparison.OrdinalIgnoreCase)
                       || databasePathOrConnectionString.Contains("Mode=Memory", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            var dir = Path.GetDirectoryName(databasePathOrConnectionString);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePathOrConnectionString,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Shared
            }.ToString();
            _isInMemory = false;
        }
    }

    public static SqliteDatabase CreateInMemory(string? uniqueName = null)
    {
        string dbName = uniqueName ?? $"nback_mem_{Guid.NewGuid():N}";
        string connStr = $"Data Source={dbName};Mode=Memory;Cache=Shared";
        return new SqliteDatabase(connStr, isRawConnectionString: true);
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);

        await using var pragmaCmd = conn.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA foreign_keys = ON;";
        await pragmaCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        return conn;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_isInMemory && _keepAliveConnection is null)
        {
            _keepAliveConnection = new SqliteConnection(_connectionString);
            await _keepAliveConnection.OpenAsync(ct).ConfigureAwait(false);
        }

        await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);

        if (!_isInMemory)
        {
            await using var walCmd = conn.CreateCommand();
            walCmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
            await walCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        int version = await GetSchemaVersionAsync(conn, ct).ConfigureAwait(false);
        if (version < 1)
        {
            await ApplyMigrationV1Async(conn, ct).ConfigureAwait(false);
            version = 1;
        }
        if (version < 2)
        {
            await ApplyMigrationV2Async(conn, ct).ConfigureAwait(false);
        }
    }

    private static async Task<int> GetSchemaVersionAsync(SqliteConnection conn, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(result);
    }

    private static async Task ApplyMigrationV1Async(SqliteConnection conn, CancellationToken ct)
    {
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS UserProfiles (
                    Id TEXT PRIMARY KEY,
                    DisplayName TEXT NOT NULL,
                    AvatarColor TEXT NOT NULL,
                    DailyGoalBlocks INTEGER NOT NULL DEFAULT 5,
                    PreferencesJson TEXT NOT NULL,
                    CreatedAtUtc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS ProfileModeStates (
                    ProfileId TEXT NOT NULL,
                    Mode INTEGER NOT NULL,
                    CurrentNLevel INTEGER NOT NULL DEFAULT 2,
                    BestNLevel INTEGER NOT NULL DEFAULT 1,
                    UpdatedAtUtc TEXT NOT NULL,
                    PRIMARY KEY (ProfileId, Mode),
                    FOREIGN KEY (ProfileId) REFERENCES UserProfiles(Id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS TrainingSessions (
                    Id TEXT PRIMARY KEY,
                    ProfileId TEXT NOT NULL,
                    StartedAtUtc TEXT NOT NULL,
                    CompletedAtUtc TEXT NOT NULL,
                    DurationSeconds INTEGER NOT NULL,
                    Mode INTEGER NOT NULL,
                    ActiveModalities INTEGER NOT NULL,
                    NLevel INTEGER NOT NULL,
                    NextNLevel INTEGER NOT NULL,
                    AdaptiveOutcome INTEGER NOT NULL,
                    AdaptiveReason TEXT NOT NULL,
                    TrialCount INTEGER NOT NULL,
                    StimulusMs INTEGER NOT NULL,
                    IsiMs INTEGER NOT NULL,
                    TargetMatchRate REAL NOT NULL,
                    LureRate REAL NOT NULL,
                    Grid4x4 INTEGER NOT NULL,
                    Seed INTEGER NOT NULL,
                    CombinedAccuracy REAL NOT NULL,
                    CombinedDPrime REAL NOT NULL,
                    AvgReactionTimeMs REAL NULL,
                    FOREIGN KEY (ProfileId) REFERENCES UserProfiles(Id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS IX_TrainingSessions_Profile_Date
                    ON TrainingSessions (ProfileId, StartedAtUtc DESC);

                CREATE TABLE IF NOT EXISTS SessionModalityStats (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    SessionId TEXT NOT NULL,
                    Modality INTEGER NOT NULL,
                    Hits INTEGER NOT NULL,
                    Misses INTEGER NOT NULL,
                    FalseAlarms INTEGER NOT NULL,
                    CorrectRejections INTEGER NOT NULL,
                    JaeggiAccuracy REAL NOT NULL,
                    StandardAccuracy REAL NOT NULL,
                    HitRate REAL NOT NULL,
                    FalseAlarmRate REAL NOT NULL,
                    DPrime REAL NOT NULL,
                    ResponseBiasC REAL NOT NULL,
                    AvgReactionTimeMs REAL NULL,
                    MedianReactionTimeMs REAL NULL,
                    P90ReactionTimeMs REAL NULL,
                    FOREIGN KEY (SessionId) REFERENCES TrainingSessions(Id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS IX_ModalityStats_Session
                    ON SessionModalityStats (SessionId);

                CREATE TABLE IF NOT EXISTS TrialRecords (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    SessionId TEXT NOT NULL,
                    TrialIndex INTEGER NOT NULL,
                    PositionValue INTEGER NULL,
                    AudioValue INTEGER NULL,
                    ColorValue INTEGER NULL,
                    ShapeValue INTEGER NULL,
                    ExpectedMatchesMask INTEGER NOT NULL,
                    LureModalitiesMask INTEGER NOT NULL,
                    UserResponsesMask INTEGER NOT NULL,
                    PosReactionMs INTEGER NULL,
                    AudioReactionMs INTEGER NULL,
                    ColorReactionMs INTEGER NULL,
                    ShapeReactionMs INTEGER NULL,
                    FOREIGN KEY (SessionId) REFERENCES TrainingSessions(Id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS IX_TrialRecords_Session
                    ON TrialRecords (SessionId, TrialIndex);

                CREATE TABLE IF NOT EXISTS UserAchievements (
                    ProfileId TEXT NOT NULL,
                    AchievementKey TEXT NOT NULL,
                    UnlockedAtUtc TEXT NOT NULL,
                    PRIMARY KEY (ProfileId, AchievementKey),
                    FOREIGN KEY (ProfileId) REFERENCES UserProfiles(Id) ON DELETE CASCADE
                );

                PRAGMA user_version = 1;
                """;

            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task ApplyMigrationV2Async(SqliteConnection conn, CancellationToken ct)
    {
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                ALTER TABLE TrialRecords ADD COLUMN ArithmeticValue INTEGER NULL;
                ALTER TABLE TrialRecords ADD COLUMN ArithmeticReactionMs INTEGER NULL;
                PRAGMA user_version = 2;
                """;
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_keepAliveConnection is not null)
        {
            await _keepAliveConnection.DisposeAsync().ConfigureAwait(false);
            _keepAliveConnection = null;
        }
    }
}

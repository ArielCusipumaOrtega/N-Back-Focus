using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using NBack.Core.Analytics;
using NBack.Core.Models;
using NBack.Data.Database;
using NBack.Data.Models;

namespace NBack.Data.Repositories;

public sealed class SqliteNBackRepository(SqliteDatabase database) : INBackRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<UserProfile> EnsureDefaultProfileAsync(CancellationToken ct = default)
    {
        var profiles = await GetProfilesAsync(ct).ConfigureAwait(false);
        if (profiles.Count > 0)
            return profiles[0];

        return await CreateProfileAsync("Jugador Principal", "#38BDF8", 5, new UserPreferences(), ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UserProfile>> GetProfilesAsync(CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, DisplayName, AvatarColor, DailyGoalBlocks, PreferencesJson, CreatedAtUtc FROM UserProfiles ORDER BY CreatedAtUtc ASC;";

        var list = new List<UserProfile>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(ReadProfile(reader));
        }

        return list;
    }

    public async Task<UserProfile?> GetProfileByIdAsync(Guid profileId, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, DisplayName, AvatarColor, DailyGoalBlocks, PreferencesJson, CreatedAtUtc FROM UserProfiles WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", profileId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? ReadProfile(reader) : null;
    }

    public async Task<UserProfile> CreateProfileAsync(
        string displayName,
        string avatarColor = "#38BDF8",
        int dailyGoalBlocks = 5,
        UserPreferences? preferences = null,
        CancellationToken ct = default)
    {
        var profile = new UserProfile(
            Id: Guid.NewGuid(),
            DisplayName: string.IsNullOrWhiteSpace(displayName) ? "Jugador" : displayName.Trim(),
            AvatarColor: avatarColor,
            DailyGoalBlocks: Math.Clamp(dailyGoalBlocks, 1, 50),
            Preferences: preferences ?? new UserPreferences(),
            CreatedAtUtc: DateTimeOffset.UtcNow);

        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO UserProfiles (Id, DisplayName, AvatarColor, DailyGoalBlocks, PreferencesJson, CreatedAtUtc)
            VALUES ($id, $name, $color, $goal, $prefs, $created);
            """;
        cmd.Parameters.AddWithValue("$id", profile.Id.ToString());
        cmd.Parameters.AddWithValue("$name", profile.DisplayName);
        cmd.Parameters.AddWithValue("$color", profile.AvatarColor);
        cmd.Parameters.AddWithValue("$goal", profile.DailyGoalBlocks);
        cmd.Parameters.AddWithValue("$prefs", JsonSerializer.Serialize(profile.Preferences, JsonOptions));
        cmd.Parameters.AddWithValue("$created", profile.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        return profile;
    }

    public async Task UpdateProfileAsync(UserProfile profile, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE UserProfiles
            SET DisplayName = $name, AvatarColor = $color, DailyGoalBlocks = $goal, PreferencesJson = $prefs
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", profile.Id.ToString());
        cmd.Parameters.AddWithValue("$name", profile.DisplayName);
        cmd.Parameters.AddWithValue("$color", profile.AvatarColor);
        cmd.Parameters.AddWithValue("$goal", profile.DailyGoalBlocks);
        cmd.Parameters.AddWithValue("$prefs", JsonSerializer.Serialize(profile.Preferences, JsonOptions));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteProfileAsync(Guid profileId, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM UserProfiles WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", profileId.ToString());
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<ProfileModeState> GetOrCreateModeStateAsync(Guid profileId, GameModePreset mode, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CurrentNLevel, BestNLevel, UpdatedAtUtc FROM ProfileModeStates WHERE ProfileId = $pid AND Mode = $mode;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());
        cmd.Parameters.AddWithValue("$mode", (int)mode);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return new ProfileModeState(
                profileId,
                mode,
                reader.GetInt32(0),
                reader.GetInt32(1),
                DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture));
        }

        int defaultN = mode is GameModePreset.Triple or GameModePreset.Quad or GameModePreset.DualArithmetic ? 1 : 2;
        var initial = new ProfileModeState(profileId, mode, defaultN, defaultN, DateTimeOffset.UtcNow);
        await UpsertModeStateAsync(initial, ct).ConfigureAwait(false);
        return initial;
    }

    public async Task<IReadOnlyList<ProfileModeState>> GetAllModeStatesAsync(Guid profileId, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Mode, CurrentNLevel, BestNLevel, UpdatedAtUtc FROM ProfileModeStates WHERE ProfileId = $pid ORDER BY Mode ASC;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());

        var list = new List<ProfileModeState>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new ProfileModeState(
                profileId,
                (GameModePreset)reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture)));
        }
        return list;
    }

    public async Task UpsertModeStateAsync(ProfileModeState state, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await UpsertModeStateInternalAsync(conn, null, state, ct).ConfigureAwait(false);
    }

    public async Task<SavedSessionOutcome> SaveCompletedSessionAsync(Guid profileId, SessionResult result, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            var summaryRow = new SessionSummaryRow(
                Id: result.SessionId,
                ProfileId: profileId,
                StartedAtUtc: result.StartedAtUtc,
                CompletedAtUtc: result.CompletedAtUtc,
                DurationSeconds: result.DurationSeconds,
                Mode: result.Config.Mode,
                ActiveModalities: result.Config.ActiveModalities,
                NLevel: result.Config.NLevel,
                NextNLevel: result.AdaptiveDecision.NextN,
                AdaptiveOutcome: result.AdaptiveDecision.Outcome,
                AdaptiveReason: result.AdaptiveDecision.Reason,
                TrialCount: result.Config.TotalTrials,
                StimulusMs: result.Config.StimulusDurationMs,
                IsiMs: result.Config.InterStimulusMs,
                TargetMatchRate: result.Config.TargetMatchRate,
                LureRate: result.Config.LureRate,
                Grid4x4: result.Config.Grid4x4,
                Seed: result.SeedUsed,
                CombinedAccuracy: result.CombinedAccuracy,
                CombinedDPrime: result.CombinedDPrime,
                AvgReactionTimeMs: result.AvgReactionTimeMs);

            var trialRows = result.Trials.Select(t => new TrialRecordRow(
                TrialIndex: t.TrialIndex,
                PositionValue: t.Stimulus.Position,
                AudioValue: t.Stimulus.Audio,
                ColorValue: t.Stimulus.Color,
                ShapeValue: t.Stimulus.Shape,
                ExpectedMatches: t.Stimulus.ExpectedMatches,
                LureModalities: t.Stimulus.LureModalities,
                UserResponses: t.UserResponses,
                PosReactionMs: t.GetReactionTimeMs(StimulusModality.Position),
                AudioReactionMs: t.GetReactionTimeMs(StimulusModality.Audio),
                ColorReactionMs: t.GetReactionTimeMs(StimulusModality.Color),
                ShapeReactionMs: t.GetReactionTimeMs(StimulusModality.Shape),
                ArithmeticValue: t.Stimulus.ArithmeticValue,
                ArithmeticReactionMs: t.GetReactionTimeMs(StimulusModality.Arithmetic))).ToList();

            await InsertSessionGraphAsync(conn, tx, summaryRow, result.ModalityScores, trialRows, ct).ConfigureAwait(false);

            // Actualizar estado adaptativo del modo
            var existingState = await GetModeStateInternalAsync(conn, tx, profileId, result.Config.Mode, ct).ConfigureAwait(false);
            int bestN = Math.Max(existingState?.BestNLevel ?? 1, result.Config.NLevel);
            if (result.AdaptiveDecision.Outcome == AdaptiveOutcome.LevelUp)
            {
                bestN = Math.Max(bestN, result.AdaptiveDecision.NextN);
            }

            var updatedModeState = new ProfileModeState(
                ProfileId: profileId,
                Mode: result.Config.Mode,
                CurrentNLevel: result.Config.AdaptiveEnabled ? result.AdaptiveDecision.NextN : (existingState?.CurrentNLevel ?? result.Config.NLevel),
                BestNLevel: bestN,
                UpdatedAtUtc: result.CompletedAtUtc);

            await UpsertModeStateInternalAsync(conn, tx, updatedModeState, ct).ConfigureAwait(false);

            // Recalcular racha y evaluar logros desbloqueados
            var allTimestamps = await GetSessionTimestampsInternalAsync(conn, tx, profileId, ct).ConfigureAwait(false);
            var streak = StreakCalculator.Calculate(allTimestamps);
            var unlockedSet = await GetAchievementKeysInternalAsync(conn, tx, profileId, ct).ConfigureAwait(false);

            var newlyUnlocked = AchievementEvaluator.EvaluateNewlyUnlocked(
                new AchievementContext(allTimestamps.Count, streak.CurrentStreakDays, streak.LongestStreakDays, result),
                unlockedSet);

            foreach (var key in newlyUnlocked)
            {
                await InsertAchievementInternalAsync(conn, tx, profileId, key, result.CompletedAtUtc, ct).ConfigureAwait(false);
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);

            return new SavedSessionOutcome(result.SessionId, newlyUnlocked, streak, updatedModeState);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IReadOnlyList<SessionSummaryRow>> GetSessionsAsync(
        Guid profileId,
        GameModePreset? modeFilter = null,
        DateTimeOffset? sinceUtc = null,
        int? limit = null,
        CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();

        var clauses = new List<string> { "ProfileId = $pid" };
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());

        if (modeFilter.HasValue)
        {
            clauses.Add("Mode = $mode");
            cmd.Parameters.AddWithValue("$mode", (int)modeFilter.Value);
        }

        if (sinceUtc.HasValue)
        {
            clauses.Add("StartedAtUtc >= $since");
            cmd.Parameters.AddWithValue("$since", sinceUtc.Value.ToString("O", CultureInfo.InvariantCulture));
        }

        string limitSql = limit.HasValue ? $" LIMIT {limit.Value}" : string.Empty;
        cmd.CommandText = $"""
            SELECT Id, ProfileId, StartedAtUtc, CompletedAtUtc, DurationSeconds, Mode, ActiveModalities,
                   NLevel, NextNLevel, AdaptiveOutcome, AdaptiveReason, TrialCount, StimulusMs, IsiMs,
                   TargetMatchRate, LureRate, Grid4x4, Seed, CombinedAccuracy, CombinedDPrime, AvgReactionTimeMs
            FROM TrainingSessions
            WHERE {string.Join(" AND ", clauses)}
            ORDER BY StartedAtUtc DESC{limitSql};
            """;

        var list = new List<SessionSummaryRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(ReadSessionSummary(reader));
        }

        return list;
    }

    public async Task<SessionDetailRecord?> GetSessionDetailAsync(Guid sessionId, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, ProfileId, StartedAtUtc, CompletedAtUtc, DurationSeconds, Mode, ActiveModalities,
                   NLevel, NextNLevel, AdaptiveOutcome, AdaptiveReason, TrialCount, StimulusMs, IsiMs,
                   TargetMatchRate, LureRate, Grid4x4, Seed, CombinedAccuracy, CombinedDPrime, AvgReactionTimeMs
            FROM TrainingSessions
            WHERE Id = $sid;
            """;
        cmd.Parameters.AddWithValue("$sid", sessionId.ToString());

        SessionSummaryRow? summary = null;
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            if (await reader.ReadAsync(ct).ConfigureAwait(false))
                summary = ReadSessionSummary(reader);
        }

        if (summary is null)
            return null;

        var modalities = await ReadModalityScoresAsync(conn, sessionId, ct).ConfigureAwait(false);
        var trials = await ReadTrialRecordsAsync(conn, sessionId, ct).ConfigureAwait(false);

        return new SessionDetailRecord(summary, modalities, trials);
    }

    public async Task<IReadOnlyList<SessionDetailRecord>> GetAllSessionDetailsAsync(Guid profileId, CancellationToken ct = default)
    {
        var summaries = await GetSessionsAsync(profileId, ct: ct).ConfigureAwait(false);
        var result = new List<SessionDetailRecord>(summaries.Count);

        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        foreach (var summary in summaries)
        {
            var modalities = await ReadModalityScoresAsync(conn, summary.Id, ct).ConfigureAwait(false);
            var trials = await ReadTrialRecordsAsync(conn, summary.Id, ct).ConfigureAwait(false);
            result.Add(new SessionDetailRecord(summary, modalities, trials));
        }

        return result;
    }

    public async Task<IReadOnlyList<UnlockedAchievement>> GetUnlockedAchievementsAsync(Guid profileId, CancellationToken ct = default)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT AchievementKey, UnlockedAtUtc FROM UserAchievements WHERE ProfileId = $pid ORDER BY UnlockedAtUtc DESC;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());

        var list = new List<UnlockedAchievement>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new UnlockedAchievement(
                reader.GetString(0),
                DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture)));
        }

        return list;
    }

    public async Task<ProfileDashboardStats> GetDashboardStatsAsync(Guid profileId, GameModePreset? modeFilter = null, CancellationToken ct = default)
    {
        var allSessions = await GetSessionsAsync(profileId, ct: ct).ConfigureAwait(false);
        var filtered = modeFilter.HasValue
            ? allSessions.Where(s => s.Mode == modeFilter.Value).ToList()
            : allSessions.ToList();

        var streak = StreakCalculator.Calculate(allSessions.Select(s => s.StartedAtUtc));
        var heatmap = StreakCalculator.BuildHeatmap(allSessions.Select(s => s.StartedAtUtc), days: 90);
        var achievements = await GetUnlockedAchievementsAsync(profileId, ct).ConfigureAwait(false);

        var cutoff7d = DateTimeOffset.UtcNow.AddDays(-7);
        var last7d = filtered.Where(s => s.StartedAtUtc >= cutoff7d).ToList();
        var window = last7d.Count > 0 ? last7d : filtered;

        int peakN = filtered.Count > 0 ? filtered.Max(s => s.NLevel) : 0;
        double avgDPrime = window.Count > 0 ? window.Average(s => s.CombinedDPrime) : 0.0;
        double avgAcc = window.Count > 0 ? window.Average(s => s.CombinedAccuracy) : 0.0;

        var rtValues = window.Where(s => s.AvgReactionTimeMs.HasValue).Select(s => s.AvgReactionTimeMs!.Value).ToList();
        double? avgRt = rtValues.Count > 0 ? rtValues.Average() : null;
        var overallLureResistance = await ComputeProfileLureResistanceAsync(profileId, modeFilter, ct).ConfigureAwait(false);

        return new ProfileDashboardStats(
            TotalSessions: filtered.Count,
            PeakNLevel: peakN,
            AvgDPrimeLast7Days: avgDPrime,
            AvgAccuracyLast7Days: avgAcc,
            AvgReactionTimeMsLast7Days: avgRt,
            Streak: streak,
            Heatmap90Days: heatmap,
            UnlockedAchievements: achievements,
            RecentSessions: filtered.Take(50).ToList(),
            OverallLureResistance: overallLureResistance);
    }

    private async Task<LureResistanceSummary> ComputeProfileLureResistanceAsync(
        Guid profileId,
        GameModePreset? modeFilter,
        CancellationToken ct)
    {
        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        string modeClause = modeFilter.HasValue ? " AND s.Mode = $mode" : string.Empty;
        cmd.CommandText = $"""
            SELECT t.TrialIndex, t.LureModalitiesMask, t.UserResponsesMask, s.ActiveModalities, s.NLevel
            FROM TrialRecords t
            INNER JOIN TrainingSessions s ON s.Id = t.SessionId
            WHERE s.ProfileId = $pid AND t.LureModalitiesMask != 0{modeClause};
            """;
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());
        if (modeFilter.HasValue)
            cmd.Parameters.AddWithValue("$mode", (int)modeFilter.Value);

        int presented = 0;
        int resisted = 0;
        int falseAlarms = 0;

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            int trialIndex = reader.GetInt32(0);
            var lureMask = (StimulusModality)reader.GetInt32(1);
            var userMask = (StimulusModality)reader.GetInt32(2);
            var activeMask = (StimulusModality)reader.GetInt32(3);
            int nLevel = reader.GetInt32(4);

            if (trialIndex < nLevel)
                continue;

            foreach (var mod in activeMask.EnumerateActive())
            {
                if ((lureMask & mod) != mod)
                    continue;

                presented++;
                if ((userMask & mod) == mod)
                    falseAlarms++;
                else
                    resisted++;
            }
        }

        return presented == 0
            ? LureResistanceSummary.Empty
            : new LureResistanceSummary(presented, resisted, falseAlarms);
    }

    public async Task<ImportBackupSummary> ImportBackupAsync(ProfileBackupDocument backup, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(backup);

        await using var conn = await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            bool profileExists;
            await using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.Transaction = tx;
                checkCmd.CommandText = "SELECT COUNT(1) FROM UserProfiles WHERE Id = $id;";
                checkCmd.Parameters.AddWithValue("$id", backup.Profile.Id.ToString());
                profileExists = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct).ConfigureAwait(false)) > 0;
            }

            if (!profileExists)
            {
                await using var insertProfile = conn.CreateCommand();
                insertProfile.Transaction = tx;
                insertProfile.CommandText = """
                    INSERT INTO UserProfiles (Id, DisplayName, AvatarColor, DailyGoalBlocks, PreferencesJson, CreatedAtUtc)
                    VALUES ($id, $name, $color, $goal, $prefs, $created);
                    """;
                insertProfile.Parameters.AddWithValue("$id", backup.Profile.Id.ToString());
                insertProfile.Parameters.AddWithValue("$name", backup.Profile.DisplayName);
                insertProfile.Parameters.AddWithValue("$color", backup.Profile.AvatarColor);
                insertProfile.Parameters.AddWithValue("$goal", backup.Profile.DailyGoalBlocks);
                insertProfile.Parameters.AddWithValue("$prefs", JsonSerializer.Serialize(backup.Profile.Preferences, JsonOptions));
                insertProfile.Parameters.AddWithValue("$created", backup.Profile.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
                await insertProfile.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            int importedSessions = 0;
            int skippedSessions = 0;

            foreach (var session in backup.Sessions)
            {
                bool exists;
                await using (var chk = conn.CreateCommand())
                {
                    chk.Transaction = tx;
                    chk.CommandText = "SELECT COUNT(1) FROM TrainingSessions WHERE Id = $sid;";
                    chk.Parameters.AddWithValue("$sid", session.Summary.Id.ToString());
                    exists = Convert.ToInt32(await chk.ExecuteScalarAsync(ct).ConfigureAwait(false)) > 0;
                }

                if (exists)
                {
                    skippedSessions++;
                    continue;
                }

                var alignedSummary = session.Summary with { ProfileId = backup.Profile.Id };
                await InsertSessionGraphAsync(conn, tx, alignedSummary, session.ModalityScores, session.Trials, ct).ConfigureAwait(false);
                importedSessions++;
            }

            foreach (var modeState in backup.ModeStates)
            {
                var aligned = modeState with { ProfileId = backup.Profile.Id };
                var existing = await GetModeStateInternalAsync(conn, tx, aligned.ProfileId, aligned.Mode, ct).ConfigureAwait(false);
                if (existing is null || aligned.UpdatedAtUtc > existing.UpdatedAtUtc)
                {
                    var merged = aligned with { BestNLevel = Math.Max(aligned.BestNLevel, existing?.BestNLevel ?? 1) };
                    await UpsertModeStateInternalAsync(conn, tx, merged, ct).ConfigureAwait(false);
                }
            }

            int importedAchievements = 0;
            var existingKeys = await GetAchievementKeysInternalAsync(conn, tx, backup.Profile.Id, ct).ConfigureAwait(false);
            foreach (var ach in backup.Achievements)
            {
                if (!existingKeys.Contains(ach.Key))
                {
                    await InsertAchievementInternalAsync(conn, tx, backup.Profile.Id, ach.Key, ach.UnlockedAtUtc, ct).ConfigureAwait(false);
                    importedAchievements++;
                }
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);

            return new ImportBackupSummary(
                ProfileId: backup.Profile.Id,
                ProfileCreated: !profileExists,
                SessionsImported: importedSessions,
                SessionsSkippedAsDuplicates: skippedSessions,
                AchievementsImported: importedAchievements);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task InsertSessionGraphAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        SessionSummaryRow summary,
        IReadOnlyList<ModalityScore> modalityScores,
        IReadOnlyList<TrialRecordRow> trials,
        CancellationToken ct)
    {
        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO TrainingSessions (
                    Id, ProfileId, StartedAtUtc, CompletedAtUtc, DurationSeconds, Mode, ActiveModalities,
                    NLevel, NextNLevel, AdaptiveOutcome, AdaptiveReason, TrialCount, StimulusMs, IsiMs,
                    TargetMatchRate, LureRate, Grid4x4, Seed, CombinedAccuracy, CombinedDPrime, AvgReactionTimeMs
                ) VALUES (
                    $id, $pid, $start, $end, $dur, $mode, $mods,
                    $n, $nextN, $outcome, $reason, $trials, $stim, $isi,
                    $matchRate, $lureRate, $grid4, $seed, $acc, $dp, $rt
                );
                """;
            cmd.Parameters.AddWithValue("$id", summary.Id.ToString());
            cmd.Parameters.AddWithValue("$pid", summary.ProfileId.ToString());
            cmd.Parameters.AddWithValue("$start", summary.StartedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$end", summary.CompletedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$dur", summary.DurationSeconds);
            cmd.Parameters.AddWithValue("$mode", (int)summary.Mode);
            cmd.Parameters.AddWithValue("$mods", (int)summary.ActiveModalities);
            cmd.Parameters.AddWithValue("$n", summary.NLevel);
            cmd.Parameters.AddWithValue("$nextN", summary.NextNLevel);
            cmd.Parameters.AddWithValue("$outcome", (int)summary.AdaptiveOutcome);
            cmd.Parameters.AddWithValue("$reason", summary.AdaptiveReason);
            cmd.Parameters.AddWithValue("$trials", summary.TrialCount);
            cmd.Parameters.AddWithValue("$stim", summary.StimulusMs);
            cmd.Parameters.AddWithValue("$isi", summary.IsiMs);
            cmd.Parameters.AddWithValue("$matchRate", summary.TargetMatchRate);
            cmd.Parameters.AddWithValue("$lureRate", summary.LureRate);
            cmd.Parameters.AddWithValue("$grid4", summary.Grid4x4 ? 1 : 0);
            cmd.Parameters.AddWithValue("$seed", summary.Seed);
            cmd.Parameters.AddWithValue("$acc", summary.CombinedAccuracy);
            cmd.Parameters.AddWithValue("$dp", summary.CombinedDPrime);
            cmd.Parameters.AddWithValue("$rt", (object?)summary.AvgReactionTimeMs ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        foreach (var m in modalityScores)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO SessionModalityStats (
                    SessionId, Modality, Hits, Misses, FalseAlarms, CorrectRejections,
                    JaeggiAccuracy, StandardAccuracy, HitRate, FalseAlarmRate, DPrime, ResponseBiasC,
                    AvgReactionTimeMs, MedianReactionTimeMs, P90ReactionTimeMs
                ) VALUES (
                    $sid, $mod, $h, $m, $fa, $cr,
                    $jAcc, $sAcc, $hr, $far, $dp, $bias,
                    $avgRt, $medRt, $p90Rt
                );
                """;
            cmd.Parameters.AddWithValue("$sid", summary.Id.ToString());
            cmd.Parameters.AddWithValue("$mod", (int)m.Modality);
            cmd.Parameters.AddWithValue("$h", m.Hits);
            cmd.Parameters.AddWithValue("$m", m.Misses);
            cmd.Parameters.AddWithValue("$fa", m.FalseAlarms);
            cmd.Parameters.AddWithValue("$cr", m.CorrectRejections);
            cmd.Parameters.AddWithValue("$jAcc", m.JaeggiAccuracy);
            cmd.Parameters.AddWithValue("$sAcc", m.StandardAccuracy);
            cmd.Parameters.AddWithValue("$hr", m.HitRate);
            cmd.Parameters.AddWithValue("$far", m.FalseAlarmRate);
            cmd.Parameters.AddWithValue("$dp", m.DPrime);
            cmd.Parameters.AddWithValue("$bias", m.ResponseBiasC);
            cmd.Parameters.AddWithValue("$avgRt", (object?)m.AvgReactionTimeMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$medRt", (object?)m.MedianReactionTimeMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$p90Rt", (object?)m.P90ReactionTimeMs ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        foreach (var t in trials)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO TrialRecords (
                    SessionId, TrialIndex, PositionValue, AudioValue, ColorValue, ShapeValue,
                    ExpectedMatchesMask, LureModalitiesMask, UserResponsesMask,
                    PosReactionMs, AudioReactionMs, ColorReactionMs, ShapeReactionMs,
                    ArithmeticValue, ArithmeticReactionMs
                ) VALUES (
                    $sid, $idx, $pos, $aud, $col, $shp,
                    $exp, $lure, $resp,
                    $posRt, $audRt, $colRt, $shpRt,
                    $arithVal, $arithRt
                );
                """;
            cmd.Parameters.AddWithValue("$sid", summary.Id.ToString());
            cmd.Parameters.AddWithValue("$idx", t.TrialIndex);
            cmd.Parameters.AddWithValue("$pos", (object?)t.PositionValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$aud", (object?)t.AudioValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$col", (object?)t.ColorValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$shp", (object?)t.ShapeValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$exp", (int)t.ExpectedMatches);
            cmd.Parameters.AddWithValue("$lure", (int)t.LureModalities);
            cmd.Parameters.AddWithValue("$resp", (int)t.UserResponses);
            cmd.Parameters.AddWithValue("$posRt", (object?)t.PosReactionMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$audRt", (object?)t.AudioReactionMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$colRt", (object?)t.ColorReactionMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$shpRt", (object?)t.ShapeReactionMs ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$arithVal", (object?)t.ArithmeticValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$arithRt", (object?)t.ArithmeticReactionMs ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }

    private static async Task<ProfileModeState?> GetModeStateInternalAsync(
        SqliteConnection conn, SqliteTransaction tx, Guid profileId, GameModePreset mode, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT CurrentNLevel, BestNLevel, UpdatedAtUtc FROM ProfileModeStates WHERE ProfileId = $pid AND Mode = $mode;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());
        cmd.Parameters.AddWithValue("$mode", (int)mode);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
            return null;

        return new ProfileModeState(
            profileId,
            mode,
            reader.GetInt32(0),
            reader.GetInt32(1),
            DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture));
    }

    private static async Task UpsertModeStateInternalAsync(
        SqliteConnection conn, SqliteTransaction? tx, ProfileModeState state, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO ProfileModeStates (ProfileId, Mode, CurrentNLevel, BestNLevel, UpdatedAtUtc)
            VALUES ($pid, $mode, $curr, $best, $upd)
            ON CONFLICT(ProfileId, Mode) DO UPDATE SET
                CurrentNLevel = excluded.CurrentNLevel,
                BestNLevel = excluded.BestNLevel,
                UpdatedAtUtc = excluded.UpdatedAtUtc;
            """;
        cmd.Parameters.AddWithValue("$pid", state.ProfileId.ToString());
        cmd.Parameters.AddWithValue("$mode", (int)state.Mode);
        cmd.Parameters.AddWithValue("$curr", state.CurrentNLevel);
        cmd.Parameters.AddWithValue("$best", state.BestNLevel);
        cmd.Parameters.AddWithValue("$upd", state.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task<List<DateTimeOffset>> GetSessionTimestampsInternalAsync(
        SqliteConnection conn, SqliteTransaction tx, Guid profileId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT StartedAtUtc FROM TrainingSessions WHERE ProfileId = $pid;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());

        var list = new List<DateTimeOffset>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(DateTimeOffset.Parse(reader.GetString(0), CultureInfo.InvariantCulture));
        }
        return list;
    }

    private static async Task<HashSet<string>> GetAchievementKeysInternalAsync(
        SqliteConnection conn, SqliteTransaction tx, Guid profileId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT AchievementKey FROM UserAchievements WHERE ProfileId = $pid;";
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());

        var set = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            set.Add(reader.GetString(0));
        }
        return set;
    }

    private static async Task InsertAchievementInternalAsync(
        SqliteConnection conn, SqliteTransaction tx, Guid profileId, string key, DateTimeOffset unlockedAtUtc, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO UserAchievements (ProfileId, AchievementKey, UnlockedAtUtc)
            VALUES ($pid, $key, $at);
            """;
        cmd.Parameters.AddWithValue("$pid", profileId.ToString());
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$at", unlockedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<ModalityScore>> ReadModalityScoresAsync(
        SqliteConnection conn, Guid sessionId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Modality, Hits, Misses, FalseAlarms, CorrectRejections,
                   JaeggiAccuracy, StandardAccuracy, HitRate, FalseAlarmRate, DPrime, ResponseBiasC,
                   AvgReactionTimeMs, MedianReactionTimeMs, P90ReactionTimeMs
            FROM SessionModalityStats
            WHERE SessionId = $sid
            ORDER BY Modality ASC;
            """;
        cmd.Parameters.AddWithValue("$sid", sessionId.ToString());

        var list = new List<ModalityScore>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new ModalityScore(
                Modality: (StimulusModality)reader.GetInt32(0),
                Hits: reader.GetInt32(1),
                Misses: reader.GetInt32(2),
                FalseAlarms: reader.GetInt32(3),
                CorrectRejections: reader.GetInt32(4),
                JaeggiAccuracy: reader.GetDouble(5),
                StandardAccuracy: reader.GetDouble(6),
                HitRate: reader.GetDouble(7),
                FalseAlarmRate: reader.GetDouble(8),
                DPrime: reader.GetDouble(9),
                ResponseBiasC: reader.GetDouble(10),
                AvgReactionTimeMs: reader.IsDBNull(11) ? null : reader.GetDouble(11),
                MedianReactionTimeMs: reader.IsDBNull(12) ? null : reader.GetDouble(12),
                P90ReactionTimeMs: reader.IsDBNull(13) ? null : reader.GetDouble(13)));
        }

        return list;
    }

    private static async Task<IReadOnlyList<TrialRecordRow>> ReadTrialRecordsAsync(
        SqliteConnection conn, Guid sessionId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT TrialIndex, PositionValue, AudioValue, ColorValue, ShapeValue,
                   ExpectedMatchesMask, LureModalitiesMask, UserResponsesMask,
                   PosReactionMs, AudioReactionMs, ColorReactionMs, ShapeReactionMs,
                   ArithmeticValue, ArithmeticReactionMs
            FROM TrialRecords
            WHERE SessionId = $sid
            ORDER BY TrialIndex ASC;
            """;
        cmd.Parameters.AddWithValue("$sid", sessionId.ToString());

        var list = new List<TrialRecordRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new TrialRecordRow(
                TrialIndex: reader.GetInt32(0),
                PositionValue: reader.IsDBNull(1) ? null : reader.GetInt32(1),
                AudioValue: reader.IsDBNull(2) ? null : reader.GetInt32(2),
                ColorValue: reader.IsDBNull(3) ? null : reader.GetInt32(3),
                ShapeValue: reader.IsDBNull(4) ? null : reader.GetInt32(4),
                ExpectedMatches: (StimulusModality)reader.GetInt32(5),
                LureModalities: (StimulusModality)reader.GetInt32(6),
                UserResponses: (StimulusModality)reader.GetInt32(7),
                PosReactionMs: reader.IsDBNull(8) ? null : reader.GetInt32(8),
                AudioReactionMs: reader.IsDBNull(9) ? null : reader.GetInt32(9),
                ColorReactionMs: reader.IsDBNull(10) ? null : reader.GetInt32(10),
                ShapeReactionMs: reader.IsDBNull(11) ? null : reader.GetInt32(11),
                ArithmeticValue: reader.IsDBNull(12) ? null : reader.GetInt32(12),
                ArithmeticReactionMs: reader.IsDBNull(13) ? null : reader.GetInt32(13)));
        }

        return list;
    }

    private static UserProfile ReadProfile(SqliteDataReader reader)
    {
        var prefsJson = reader.GetString(4);
        var prefs = JsonSerializer.Deserialize<UserPreferences>(prefsJson, JsonOptions) ?? new UserPreferences();
        return new UserProfile(
            Id: Guid.Parse(reader.GetString(0)),
            DisplayName: reader.GetString(1),
            AvatarColor: reader.GetString(2),
            DailyGoalBlocks: reader.GetInt32(3),
            Preferences: prefs,
            CreatedAtUtc: DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture));
    }

    private static SessionSummaryRow ReadSessionSummary(SqliteDataReader reader) => new(
        Id: Guid.Parse(reader.GetString(0)),
        ProfileId: Guid.Parse(reader.GetString(1)),
        StartedAtUtc: DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
        CompletedAtUtc: DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
        DurationSeconds: reader.GetInt32(4),
        Mode: (GameModePreset)reader.GetInt32(5),
        ActiveModalities: (StimulusModality)reader.GetInt32(6),
        NLevel: reader.GetInt32(7),
        NextNLevel: reader.GetInt32(8),
        AdaptiveOutcome: (AdaptiveOutcome)reader.GetInt32(9),
        AdaptiveReason: reader.GetString(10),
        TrialCount: reader.GetInt32(11),
        StimulusMs: reader.GetInt32(12),
        IsiMs: reader.GetInt32(13),
        TargetMatchRate: reader.GetDouble(14),
        LureRate: reader.GetDouble(15),
        Grid4x4: reader.GetInt32(16) == 1,
        Seed: reader.GetInt32(17),
        CombinedAccuracy: reader.GetDouble(18),
        CombinedDPrime: reader.GetDouble(19),
        AvgReactionTimeMs: reader.IsDBNull(20) ? null : reader.GetDouble(20));
}

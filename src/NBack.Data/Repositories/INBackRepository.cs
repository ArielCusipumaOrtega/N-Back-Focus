using NBack.Core.Models;
using NBack.Data.Models;

namespace NBack.Data.Repositories;

public interface INBackRepository
{
    Task<UserProfile> EnsureDefaultProfileAsync(CancellationToken ct = default);
    Task<IReadOnlyList<UserProfile>> GetProfilesAsync(CancellationToken ct = default);
    Task<UserProfile?> GetProfileByIdAsync(Guid profileId, CancellationToken ct = default);
    Task<UserProfile> CreateProfileAsync(string displayName, string avatarColor = "#38BDF8", int dailyGoalBlocks = 5, UserPreferences? preferences = null, CancellationToken ct = default);
    Task UpdateProfileAsync(UserProfile profile, CancellationToken ct = default);
    Task DeleteProfileAsync(Guid profileId, CancellationToken ct = default);

    Task<ProfileModeState> GetOrCreateModeStateAsync(Guid profileId, GameModePreset mode, CancellationToken ct = default);
    Task<IReadOnlyList<ProfileModeState>> GetAllModeStatesAsync(Guid profileId, CancellationToken ct = default);
    Task UpsertModeStateAsync(ProfileModeState state, CancellationToken ct = default);

    Task<SavedSessionOutcome> SaveCompletedSessionAsync(Guid profileId, SessionResult result, CancellationToken ct = default);
    Task<IReadOnlyList<SessionSummaryRow>> GetSessionsAsync(Guid profileId, GameModePreset? modeFilter = null, DateTimeOffset? sinceUtc = null, int? limit = null, CancellationToken ct = default);
    Task<SessionDetailRecord?> GetSessionDetailAsync(Guid sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<SessionDetailRecord>> GetAllSessionDetailsAsync(Guid profileId, CancellationToken ct = default);

    Task<IReadOnlyList<UnlockedAchievement>> GetUnlockedAchievementsAsync(Guid profileId, CancellationToken ct = default);
    Task<ProfileDashboardStats> GetDashboardStatsAsync(Guid profileId, GameModePreset? modeFilter = null, CancellationToken ct = default);
    Task<ImportBackupSummary> ImportBackupAsync(ProfileBackupDocument backup, CancellationToken ct = default);
}

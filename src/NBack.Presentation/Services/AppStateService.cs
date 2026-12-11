using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Core.Session;
using NBack.Data.Models;
using NBack.Data.Repositories;
using NBack.Presentation.Abstractions;

namespace NBack.Presentation.Services;

/// <summary>
/// Estado global de la sesión de usuario: perfil activo, configuración de partida en curso,
/// sesión diaria guiada y último resultado. Totalmente desacoplado de MAUI para pruebas unitarias.
/// </summary>
public sealed class AppStateService(
    INBackRepository repository,
    IDevicePlatformService devicePlatform,
    Func<CancellationToken, Task>? initializeStorageAsync = null)
{
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public UserProfile? ActiveProfile { get; private set; }
    public SessionConfig? PendingSessionConfig { get; set; }
    public bool IsTutorialSession { get; set; }
    public SessionResult? LastSessionResult { get; set; }
    public SavedSessionOutcome? LastSavedOutcome { get; set; }
    public SessionDetailRecord? SelectedHistoryDetail { get; set; }
    public GuidedWorkoutState? ActiveGuidedWorkout { get; set; }

    public event Action? ProfileChanged;
    public event Action? DataUpdated;

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (_initialized && ActiveProfile is not null)
            return;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_initialized && ActiveProfile is not null)
                return;

            if (initializeStorageAsync is not null)
            {
                await initializeStorageAsync(ct);
            }

            ActiveProfile = await repository.EnsureDefaultProfileAsync(ct);
            ApplyPreferences(ActiveProfile.Preferences);
            _initialized = true;
            ProfileChanged?.Invoke();
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task SetActiveProfileAsync(Guid profileId, CancellationToken ct = default)
    {
        var profile = await repository.GetProfileByIdAsync(profileId, ct);
        if (profile is null)
            return;

        ActiveProfile = profile;
        ApplyPreferences(profile.Preferences);
        ProfileChanged?.Invoke();
        DataUpdated?.Invoke();
    }

    public async Task SaveActiveProfileAsync(UserProfile updated, CancellationToken ct = default)
    {
        await repository.UpdateProfileAsync(updated, ct);
        ActiveProfile = updated;
        ApplyPreferences(updated.Preferences);
        ProfileChanged?.Invoke();
        DataUpdated?.Invoke();
    }

    public void NotifyDataUpdated() => DataUpdated?.Invoke();

    private void ApplyPreferences(UserPreferences prefs)
    {
        devicePlatform.ApplyTheme(prefs.ThemeMode);
        LocalizedStrings.Current.SetLanguage(prefs.Language);
    }
}

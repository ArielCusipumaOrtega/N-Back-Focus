using NBack.Audio.Abstractions;
using NBack.Core.Analytics;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Data.Models;
using NBack.Data.Repositories;
using NBack.Presentation.Abstractions;
using NBack.Presentation.Services;
using NBack.Presentation.ViewModels;

namespace NBack.Tests;

public sealed class ViewModelsAndLocalizationTests : IDisposable
{
    public void Dispose()
    {
        // Restaurar idioma español por defecto al finalizar cada prueba
        LocalizedStrings.Current.SetLanguage("es");
    }

    [Fact]
    public void LocalizedStrings_SwitchesBetweenSpanishAndEnglishAndNotifies()
    {
        int notifications = 0;
        void Handler(object? s, System.ComponentModel.PropertyChangedEventArgs e) => notifications++;
        LocalizedStrings.Current.PropertyChanged += Handler;

        try
        {
            LocalizedStrings.Current.SetLanguage("es");
            Assert.Equal("Entrenar", LocalizedStrings.Current.TabTrain);
            Assert.Equal("Ajustes", LocalizedStrings.Current.TabSettings);

            LocalizedStrings.Current.SetLanguage("en");
            Assert.Equal("en", LocalizedStrings.Current.LanguageCode);
            Assert.Equal("Train", LocalizedStrings.Current.TabTrain);
            Assert.Equal("Settings", LocalizedStrings.Current.TabSettings);
            Assert.Equal("Position", StimulusModality.Position.ToShortName());
            Assert.Equal("Dual + Arithmetic", GameModePreset.DualArithmetic.ToDisplayName());
            Assert.True(notifications >= 1);
        }
        finally
        {
            LocalizedStrings.Current.PropertyChanged -= Handler;
        }
    }

    [Fact]
    public void AppResources_SpanishAndEnglishHaveCompleteKeyParity()
    {
        var esSet = LocalizedStrings.ResourceManager.GetResourceSet(new System.Globalization.CultureInfo("es"), createIfNotExists: true, tryParents: true)!;
        var enSet = LocalizedStrings.ResourceManager.GetResourceSet(new System.Globalization.CultureInfo("en"), createIfNotExists: true, tryParents: false)!;

        var esKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in esSet)
        {
            string key = (string)entry.Key;
            Assert.False(string.IsNullOrWhiteSpace(entry.Value?.ToString()), $"Clave vacía en ES: {key}");
            esKeys.Add(key);
        }

        var enKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in enSet)
        {
            string key = (string)entry.Key;
            Assert.False(string.IsNullOrWhiteSpace(entry.Value?.ToString()), $"Clave vacía en EN: {key}");
            enKeys.Add(key);
        }

        var missingInEn = esKeys.Except(enKeys).ToList();
        var missingInEs = enKeys.Except(esKeys).ToList();
        Assert.Empty(missingInEn);
        Assert.Empty(missingInEs);
        Assert.True(esKeys.Count >= 120, $"Se esperaban >= 120 claves localizadas, encontradas: {esKeys.Count}");
    }

    [Fact]
    public async Task HomeViewModel_LoadsProfileSwitchesModesAdjustsNAndStartsGuidedWorkout()
    {
        var repo = new FakeNBackRepository();
        var nav = new FakeNavigationService();
        var dispatcher = new FakeUiDispatcher();
        var platform = new FakeDevicePlatformService();
        var keyboard = new KeyboardInputService();
        var appState = new AppStateService(repo, platform);

        var vm = new HomeViewModel(appState, repo, keyboard, nav, dispatcher, platform);
        await vm.LoadAsync();

        Assert.Equal("Jugador Test", vm.ProfileName);
        Assert.Equal(2, vm.CurrentNLevel);
        Assert.Equal(3, vm.BlocksToday);

        // Cambiar a Dual + Aritmética y subir N manualmente
        await vm.SelectModeCommand.ExecuteAsync(nameof(GameModePreset.DualArithmetic));
        Assert.True(vm.IsDualArithmeticSelected);
        await vm.AdjustNLevelCommand.ExecuteAsync("1");
        Assert.True(repo.UpsertModeStateCalls >= 1);

        // Iniciar Sesión Diaria Guiada
        vm.SelectPresetCommand.Execute("2"); // Auto-Velocidad
        await vm.StartGuidedWorkoutCommand.ExecuteAsync(null);

        Assert.NotNull(appState.ActiveGuidedWorkout);
        Assert.Equal(5, appState.ActiveGuidedWorkout!.TotalBlocks);
        Assert.NotNull(appState.PendingSessionConfig);
        Assert.True(appState.PendingSessionConfig!.AdaptiveSpeedEnabled);
        Assert.Equal(GameModePreset.DualArithmetic, appState.PendingSessionConfig.Mode);
        Assert.Equal(["game"], nav.NavigatedRoutes);
    }

    [Fact]
    public async Task GameViewModel_FullDeterministicRun_PlaysAudioSavesSessionAndNavigatesToSummary()
    {
        var repo = new FakeNBackRepository();
        var audio = new FakeAudioFeedbackService();
        var nav = new FakeNavigationService();
        var dispatcher = new FakeUiDispatcher();
        var platform = new FakeDevicePlatformService();
        var keyboard = new KeyboardInputService();
        var appState = new AppStateService(repo, platform);

        await appState.EnsureInitializedAsync();
        appState.PendingSessionConfig = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 1,
            BaseTrials: 6,
            StimulusDurationMs: 500,
            InterStimulusMs: 1500,
            CountdownSeconds: 0,
            Seed: 42);

        var vm = new GameViewModel(appState, repo, audio, keyboard, nav, dispatcher, platform);
        var pulsedModalities = new List<StimulusModality>();
        vm.RequestButtonPulse += m => pulsedModalities.Add(m);

        await vm.InitializeAndStartAsync();
        Assert.Contains(AudioPackKind.LettersEs, audio.PreloadedPacks);
        Assert.True(platform.KeepScreenOn);
        Assert.NotNull(vm.CurrentBoardSnapshot);

        // Probar pausa y reanudación con tecla Espacio
        keyboard.DispatchKey("Space");
        Assert.True(vm.IsPaused);
        keyboard.DispatchKey("Space");
        Assert.False(vm.IsPaused);

        // Recorrer todos los ensayos respondiendo por teclado (A y L) a las coincidencias reales
        for (int t = 0; t < appState.PendingSessionConfig.TotalTrials; t++)
        {
            var trial = vm.ActiveTrial!;
            vm.AdvanceFrame(TimeSpan.FromMilliseconds(250));

            if (t >= 1)
            {
                if (trial.IsMatch(StimulusModality.Position))
                    keyboard.DispatchKey("A");
                if (trial.IsMatch(StimulusModality.Audio))
                    keyboard.DispatchKey("L");
            }

            vm.AdvanceFrame(TimeSpan.FromMilliseconds(250));
            vm.AdvanceFrame(TimeSpan.FromMilliseconds(1500));
        }

        // Dar margen a la continuación async de OnSessionCompleted
        await Task.Delay(50);

        Assert.Single(repo.SavedSessions);
        Assert.True(audio.PlayedStimuli.Count >= appState.PendingSessionConfig.TotalTrials);
        Assert.True(audio.PlayedSfx.Count >= 1);
        Assert.True(pulsedModalities.Count >= 1);
        Assert.False(platform.KeepScreenOn);
        Assert.Contains("../summary", nav.NavigatedRoutes);
        Assert.NotNull(appState.LastSessionResult);
        Assert.Equal(1.0, appState.LastSessionResult!.CombinedAccuracy, precision: 3);
    }

    [Fact]
    public async Task GameViewModel_SilentVisualMode_DoesNotPlayAudioStimuliButShowsVisualLabel()
    {
        var repo = new FakeNBackRepository(new UserPreferences
        {
            MuteAudioStimuli = true,
            SoundEffectsEnabled = false
        });
        var audio = new FakeAudioFeedbackService();
        var nav = new FakeNavigationService();
        var dispatcher = new FakeUiDispatcher();
        var platform = new FakeDevicePlatformService();
        var keyboard = new KeyboardInputService();
        var appState = new AppStateService(repo, platform);

        await appState.EnsureInitializedAsync();
        appState.PendingSessionConfig = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 1,
            BaseTrials: 5,
            CountdownSeconds: 0,
            Seed: 12);

        var vm = new GameViewModel(appState, repo, audio, keyboard, nav, dispatcher, platform);
        await vm.InitializeAndStartAsync();

        Assert.Empty(audio.PlayedStimuli);
        Assert.NotNull(vm.CurrentBoardSnapshot);
        Assert.True(vm.CurrentBoardSnapshot!.ShowVisualAudioGlyph);
        Assert.False(string.IsNullOrWhiteSpace(vm.CurrentBoardSnapshot.ActiveAudioLabel));

        vm.Cleanup();
    }

    [Fact]
    public async Task SettingsViewModel_SavesLanguageThemeAndCreatesProfileAndTestsAudio()
    {
        var repo = new FakeNBackRepository();
        var audio = new FakeAudioFeedbackService();
        var platform = new FakeDevicePlatformService();
        var appState = new AppStateService(repo, platform);

        var vm = new SettingsViewModel(appState, repo, audio);
        await vm.LoadAsync();

        vm.SelectedLanguageIndex = 1; // English
        vm.SelectedThemeIndex = 1;    // Light
        vm.AdaptiveSpeedEnabled = true;
        vm.DailyGoalBlocks = 7;

        await vm.SaveSettingsCommand.ExecuteAsync(null);

        Assert.Equal("en", LocalizedStrings.Current.LanguageCode);
        Assert.Equal("Light", platform.LastAppliedTheme);
        Assert.Equal("Settings saved successfully.", vm.StatusMessage);
        Assert.Equal(7, appState.ActiveProfile!.DailyGoalBlocks);
        Assert.True(appState.ActiveProfile.Preferences.AdaptiveSpeedEnabled);

        await vm.TestAudioCommand.ExecuteAsync(null);
        Assert.Single(audio.PlayedStimuli);

        vm.NewProfileName = "Carlos";
        await vm.CreateProfileCommand.ExecuteAsync(null);
        Assert.Equal("Carlos", appState.ActiveProfile.DisplayName);
        Assert.Equal(2, repo.Profiles.Count);
    }

    // --- Dobles de prueba (Test Doubles) ---

    private sealed class FakeNavigationService : INavigationService
    {
        public List<string> NavigatedRoutes { get; } = [];
        public Task GoToAsync(string route)
        {
            NavigatedRoutes.Add(route);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUiDispatcher : IUiDispatcher
    {
        public void BeginInvokeOnMainThread(Action action) => action();
        public Task InvokeOnMainThreadAsync(Func<Task> action) => action();
        public IFrameLoop CreateFrameLoop(TimeSpan interval, Action tick) => new NoOpFrameLoop();

        private sealed class NoOpFrameLoop : IFrameLoop
        {
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
        }
    }

    private sealed class FakeDevicePlatformService : IDevicePlatformService
    {
        public bool IsDarkTheme { get; set; } = true;
        public string? LastAppliedTheme { get; private set; }
        public bool KeepScreenOn { get; private set; }
        public int HapticCount { get; private set; }

        public void ApplyTheme(string themeMode)
        {
            LastAppliedTheme = themeMode;
            IsDarkTheme = !string.Equals(themeMode, "Light", StringComparison.OrdinalIgnoreCase);
        }

        public void SetKeepScreenOn(bool enabled) => KeepScreenOn = enabled;
        public void PerformHapticClick(bool enabled) { if (enabled) HapticCount++; }
    }

    private sealed class FakeAudioFeedbackService : IAudioFeedbackService
    {
        public List<AudioPackKind> PreloadedPacks { get; } = [];
        public List<(AudioPackKind Pack, int SymbolIndex, double Volume)> PlayedStimuli { get; } = [];
        public List<SfxKind> PlayedSfx { get; } = [];

        public Task PreloadPackAsync(AudioPackKind pack, CancellationToken ct = default)
        {
            PreloadedPacks.Add(pack);
            return Task.CompletedTask;
        }

        public Task PlayStimulusAsync(AudioPackKind pack, int symbolIndex, double volume = 0.85)
        {
            PlayedStimuli.Add((pack, symbolIndex, volume));
            return Task.CompletedTask;
        }

        public Task PlaySfxAsync(SfxKind kind, double volume = 0.70)
        {
            PlayedSfx.Add(kind);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeNBackRepository : INBackRepository
    {
        public List<UserProfile> Profiles { get; } = [];
        public Dictionary<(Guid, GameModePreset), ProfileModeState> ModeStates { get; } = [];
        public List<SessionResult> SavedSessions { get; } = [];
        public int UpsertModeStateCalls { get; private set; }

        public FakeNBackRepository(UserPreferences? initialPrefs = null)
        {
            var defaultProfile = new UserProfile(
                Guid.NewGuid(),
                "Jugador Test",
                "#38BDF8",
                DailyGoalBlocks: 5,
                Preferences: initialPrefs ?? new UserPreferences(),
                CreatedAtUtc: DateTimeOffset.UtcNow);
            Profiles.Add(defaultProfile);
        }

        public Task<UserProfile> EnsureDefaultProfileAsync(CancellationToken ct = default) =>
            Task.FromResult(Profiles[0]);

        public Task<IReadOnlyList<UserProfile>> GetProfilesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UserProfile>>(Profiles.ToList());

        public Task<UserProfile?> GetProfileByIdAsync(Guid profileId, CancellationToken ct = default) =>
            Task.FromResult(Profiles.FirstOrDefault(p => p.Id == profileId));

        public Task<UserProfile> CreateProfileAsync(string displayName, string avatarColor = "#38BDF8", int dailyGoalBlocks = 5, UserPreferences? preferences = null, CancellationToken ct = default)
        {
            var created = new UserProfile(Guid.NewGuid(), displayName, avatarColor, dailyGoalBlocks, preferences ?? new UserPreferences(), DateTimeOffset.UtcNow);
            Profiles.Add(created);
            return Task.FromResult(created);
        }

        public Task UpdateProfileAsync(UserProfile profile, CancellationToken ct = default)
        {
            int idx = Profiles.FindIndex(p => p.Id == profile.Id);
            if (idx >= 0) Profiles[idx] = profile;
            return Task.CompletedTask;
        }

        public Task DeleteProfileAsync(Guid profileId, CancellationToken ct = default)
        {
            Profiles.RemoveAll(p => p.Id == profileId);
            return Task.CompletedTask;
        }

        public Task<ProfileModeState> GetOrCreateModeStateAsync(Guid profileId, GameModePreset mode, CancellationToken ct = default)
        {
            var key = (profileId, mode);
            if (!ModeStates.TryGetValue(key, out var state))
            {
                state = new ProfileModeState(profileId, mode, mode == GameModePreset.Dual ? 2 : 1, 2, DateTimeOffset.UtcNow);
                ModeStates[key] = state;
            }
            return Task.FromResult(state);
        }

        public Task<IReadOnlyList<ProfileModeState>> GetAllModeStatesAsync(Guid profileId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProfileModeState>>(ModeStates.Values.Where(v => v.ProfileId == profileId).ToList());

        public Task UpsertModeStateAsync(ProfileModeState state, CancellationToken ct = default)
        {
            UpsertModeStateCalls++;
            ModeStates[(state.ProfileId, state.Mode)] = state;
            return Task.CompletedTask;
        }

        public Task<SavedSessionOutcome> SaveCompletedSessionAsync(Guid profileId, SessionResult result, CancellationToken ct = default)
        {
            SavedSessions.Add(result);
            var modeState = new ProfileModeState(profileId, result.Config.Mode, result.AdaptiveDecision.NextN, result.AdaptiveDecision.NextN, result.CompletedAtUtc);
            ModeStates[(profileId, result.Config.Mode)] = modeState;
            return Task.FromResult(new SavedSessionOutcome(result.SessionId, [], new StreakSummary(1, 1, 1, 1), modeState));
        }

        public Task<IReadOnlyList<SessionSummaryRow>> GetSessionsAsync(Guid profileId, GameModePreset? modeFilter = null, DateTimeOffset? sinceUtc = null, int? limit = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SessionSummaryRow>>([]);

        public Task<SessionDetailRecord?> GetSessionDetailAsync(Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult<SessionDetailRecord?>(null);

        public Task<IReadOnlyList<SessionDetailRecord>> GetAllSessionDetailsAsync(Guid profileId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SessionDetailRecord>>([]);

        public Task<IReadOnlyList<UnlockedAchievement>> GetUnlockedAchievementsAsync(Guid profileId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UnlockedAchievement>>([]);

        public Task<ProfileDashboardStats> GetDashboardStatsAsync(Guid profileId, GameModePreset? modeFilter = null, CancellationToken ct = default) =>
            Task.FromResult(new ProfileDashboardStats(
                TotalSessions: 4,
                PeakNLevel: 3,
                AvgDPrimeLast7Days: 2.35,
                AvgAccuracyLast7Days: 0.86,
                AvgReactionTimeMsLast7Days: 440,
                Streak: new StreakSummary(2, 5, 3, 10),
                Heatmap90Days: [],
                UnlockedAchievements: [],
                RecentSessions: []));

        public Task<ImportBackupSummary> ImportBackupAsync(ProfileBackupDocument backup, CancellationToken ct = default) =>
            Task.FromResult(new ImportBackupSummary(backup.Profile.Id, false, 0, 0, 0));
    }
}

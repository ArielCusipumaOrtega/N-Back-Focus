using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NBack.Audio.Abstractions;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Data.Repositories;
using NBack.Presentation.Services;

namespace NBack.Presentation.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly AppStateService _appState;
    private readonly INBackRepository _repository;
    private readonly IAudioFeedbackService _audio;
    private bool _isLoading;

    public SettingsViewModel(
        AppStateService appState,
        INBackRepository repository,
        IAudioFeedbackService audio)
    {
        _appState = appState;
        _repository = repository;
        _audio = audio;

        NewProfileName = string.Empty;
        DailyGoalBlocks = 5;
        AudioVolume = 0.85;
        SoundEffectsEnabled = true;
        HapticsEnabled = true;
        BaseTrials = 20;
        StimulusDurationMs = 500;
        InterStimulusMs = 2500;
        AdaptiveEnabled = true;
        AdaptiveSpeedEnabled = false;
        RealtimeFeedback = true;
        PositionKey = "A";
        ColorKey = "S";
        ShapeKey = "K";
        AudioKey = "L";
        ArithmeticKey = "M";
        StatusMessage = string.Empty;
    }

    public LocalizedStrings L => LocalizedStrings.Current;
    public ObservableCollection<UserProfile> Profiles { get; } = [];
    public IReadOnlyList<string> AudioPackNames { get; } =
    [
        "Letras (Español: C, H, K, L, Q, R, S, T)",
        "Letras (Inglés — Estándar Jaeggi)",
        "Números (1 – 8)",
        "Tonos Musicales (Síntesis PCM)"
    ];

    public IReadOnlyList<string> ThemeOptions { get; } = ["Dark", "Light", "System"];
    public IReadOnlyList<string> LanguageOptions { get; } = ["Español (es)", "English (en)", "Sistema (Auto)"];
    private static readonly string[] LanguageCodes = ["es", "en", "system"];

    [ObservableProperty] public partial UserProfile? SelectedProfile { get; set; }
    [ObservableProperty] public partial string NewProfileName { get; set; }
    [ObservableProperty] public partial int DailyGoalBlocks { get; set; }

    [ObservableProperty] public partial int SelectedAudioPackIndex { get; set; }
    [ObservableProperty] public partial double AudioVolume { get; set; }
    [ObservableProperty] public partial bool SoundEffectsEnabled { get; set; }
    [ObservableProperty] public partial bool VisualAudioOverlay { get; set; }
    [ObservableProperty] public partial bool MuteAudioStimuli { get; set; }
    [ObservableProperty] public partial bool HapticsEnabled { get; set; }

    [ObservableProperty] public partial int BaseTrials { get; set; }
    [ObservableProperty] public partial int StimulusDurationMs { get; set; }
    [ObservableProperty] public partial int InterStimulusMs { get; set; }
    [ObservableProperty] public partial int LureRatePercent { get; set; }
    [ObservableProperty] public partial bool Grid4x4 { get; set; }
    [ObservableProperty] public partial bool AdaptiveEnabled { get; set; }
    [ObservableProperty] public partial bool AdaptiveSpeedEnabled { get; set; }
    [ObservableProperty] public partial bool RealtimeFeedback { get; set; }

    [ObservableProperty] public partial string PositionKey { get; set; }
    [ObservableProperty] public partial string ColorKey { get; set; }
    [ObservableProperty] public partial string ShapeKey { get; set; }
    [ObservableProperty] public partial string AudioKey { get; set; }
    [ObservableProperty] public partial string ArithmeticKey { get; set; }
    [ObservableProperty] public partial int SelectedThemeIndex { get; set; }
    [ObservableProperty] public partial int SelectedLanguageIndex { get; set; }

    [ObservableProperty] public partial string StatusMessage { get; set; }

    public async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            await _appState.EnsureInitializedAsync();
            var allProfiles = await _repository.GetProfilesAsync();
            Profiles.Clear();
            foreach (var p in allProfiles)
                Profiles.Add(p);

            var active = _appState.ActiveProfile!;
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == active.Id) ?? Profiles.FirstOrDefault();
            BindFromProfile(active);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void BindFromProfile(UserProfile profile)
    {
        var p = profile.Preferences;
        DailyGoalBlocks = profile.DailyGoalBlocks;
        SelectedAudioPackIndex = (int)p.AudioPack;
        AudioVolume = p.AudioVolume;
        SoundEffectsEnabled = p.SoundEffectsEnabled;
        VisualAudioOverlay = p.VisualAudioOverlay;
        MuteAudioStimuli = p.MuteAudioStimuli;
        HapticsEnabled = p.HapticsEnabled;
        BaseTrials = p.BaseTrials;
        StimulusDurationMs = p.StimulusDurationMs;
        InterStimulusMs = p.InterStimulusMs;
        LureRatePercent = (int)Math.Round(p.LureRate * 100);
        Grid4x4 = p.Grid4x4;
        AdaptiveEnabled = p.AdaptiveEnabled;
        AdaptiveSpeedEnabled = p.AdaptiveSpeedEnabled;
        RealtimeFeedback = p.RealtimeFeedback;
        PositionKey = p.PositionKey;
        ColorKey = p.ColorKey;
        ShapeKey = p.ShapeKey;
        AudioKey = p.AudioKey;
        ArithmeticKey = p.ArithmeticKey;
        SelectedThemeIndex = p.ThemeMode switch
        {
            "Light" => 1,
            "System" => 2,
            _ => 0
        };
        SelectedLanguageIndex = p.Language?.ToLowerInvariant() switch
        {
            "en" => 1,
            "system" => 2,
            _ => 0
        };
    }

    partial void OnSelectedProfileChanged(UserProfile? value)
    {
        if (_isLoading || value is null || _appState.ActiveProfile?.Id == value.Id)
            return;

        _ = SwitchProfileAsync(value.Id);
    }

    private async Task SwitchProfileAsync(Guid id)
    {
        await _appState.SetActiveProfileAsync(id);
        if (_appState.ActiveProfile is not null)
        {
            _isLoading = true;
            BindFromProfile(_appState.ActiveProfile);
            _isLoading = false;
            StatusMessage = $"Perfil activo: {_appState.ActiveProfile.DisplayName}";
        }
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        if (_appState.ActiveProfile is null)
            return;

        string langCode = LanguageCodes[Math.Clamp(SelectedLanguageIndex, 0, LanguageCodes.Length - 1)];

        var prefs = new UserPreferences
        {
            AudioPack = (AudioPackKind)Math.Clamp(SelectedAudioPackIndex, 0, 3),
            AudioVolume = Math.Clamp(AudioVolume, 0.0, 1.0),
            SoundEffectsEnabled = SoundEffectsEnabled,
            VisualAudioOverlay = VisualAudioOverlay,
            MuteAudioStimuli = MuteAudioStimuli,
            HapticsEnabled = HapticsEnabled,
            ThemeMode = ThemeOptions[Math.Clamp(SelectedThemeIndex, 0, ThemeOptions.Count - 1)],
            Language = langCode,
            BaseTrials = Math.Clamp(BaseTrials, 10, 50),
            StimulusDurationMs = Math.Clamp(StimulusDurationMs, 250, 1500),
            InterStimulusMs = Math.Clamp(InterStimulusMs, 1000, 4500),
            TargetMatchRate = 0.30,
            LureRate = Math.Clamp(LureRatePercent / 100.0, 0.0, 0.35),
            Grid4x4 = Grid4x4,
            AdaptiveEnabled = AdaptiveEnabled,
            AdaptiveSpeedEnabled = AdaptiveSpeedEnabled,
            RealtimeFeedback = RealtimeFeedback,
            PositionKey = NormalizeKey(PositionKey, "A"),
            ColorKey = NormalizeKey(ColorKey, "S"),
            ShapeKey = NormalizeKey(ShapeKey, "K"),
            AudioKey = NormalizeKey(AudioKey, "L"),
            ArithmeticKey = NormalizeKey(ArithmeticKey, "M")
        };

        var updated = _appState.ActiveProfile with
        {
            DailyGoalBlocks = Math.Clamp(DailyGoalBlocks, 1, 30),
            Preferences = prefs
        };

        await _appState.SaveActiveProfileAsync(updated);
        StatusMessage = L.Get("SettingsSavedStatus");
    }

    [RelayCommand]
    private async Task TestAudioAsync()
    {
        var pack = (AudioPackKind)Math.Clamp(SelectedAudioPackIndex, 0, 3);
        await _audio.PreloadPackAsync(pack);
        int sample = Random.Shared.Next(0, 8);
        await _audio.PlayStimulusAsync(pack, sample, AudioVolume);
        StatusMessage = L.Format("SettingsPlayingSampleFormat", AudioStimulusCatalog.GetDisplayLabel(pack, sample));
    }

    [RelayCommand]
    private async Task CreateProfileAsync()
    {
        if (string.IsNullOrWhiteSpace(NewProfileName))
        {
            StatusMessage = L.Get("SettingsEmptyProfileError");
            return;
        }

        var created = await _repository.CreateProfileAsync(NewProfileName.Trim());
        NewProfileName = string.Empty;
        await _appState.SetActiveProfileAsync(created.Id);
        await LoadAsync();
        StatusMessage = L.Format("SettingsProfileCreatedFormat", created.DisplayName);
    }

    private static string NormalizeKey(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;
        string trimmed = raw.Trim().ToUpperInvariant();
        return trimmed.Length > 1 ? trimmed[..1] : trimmed;
    }
}

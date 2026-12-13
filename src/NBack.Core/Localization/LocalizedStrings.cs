using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace NBack.Core.Localization;

/// <summary>
/// Proveedor reactivo de textos localizados (es / en) respaldado por AppResources.resx.
/// Cambiar el idioma notifica PropertyChanged(null) para actualizar la UI en caliente sin reiniciar.
/// </summary>
public sealed class LocalizedStrings : INotifyPropertyChanged
{
    public static readonly ResourceManager ResourceManager =
        new("NBack.Core.Localization.AppResources", typeof(LocalizedStrings).Assembly);

    private CultureInfo _currentCulture = new("es");

    public static LocalizedStrings Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public CultureInfo CurrentCulture => _currentCulture;
    public string LanguageCode => _currentCulture.TwoLetterISOLanguageName;

    public void SetLanguage(string? languageSetting)
    {
        CultureInfo target = languageSetting?.Trim().ToLowerInvariant() switch
        {
            "en" => new CultureInfo("en"),
            "es" => new CultureInfo("es"),
            "system" => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase)
                ? new CultureInfo("en")
                : new CultureInfo("es"),
            _ => new CultureInfo("es")
        };

        if (_currentCulture.Name == target.Name)
            return;

        _currentCulture = target;
        CultureInfo.CurrentUICulture = target;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    public string Get(string key) =>
        ResourceManager.GetString(key, _currentCulture) ?? key;

    public string Format(string key, params object[] args) =>
        string.Format(_currentCulture, Get(key), args);

    // Navegación
    public string TabTrain => Get(nameof(TabTrain));
    public string TabStats => Get(nameof(TabStats));
    public string TabSettings => Get(nameof(TabSettings));

    // Modalidades y Chips
    public string ModalityPosition => Get(nameof(ModalityPosition));
    public string ModalityAudio => Get(nameof(ModalityAudio));
    public string ModalityColor => Get(nameof(ModalityColor));
    public string ModalityShape => Get(nameof(ModalityShape));
    public string ModalityArithmetic => Get(nameof(ModalityArithmetic));
    public string ModalityArithmeticShort => Get(nameof(ModalityArithmeticShort));

    public string ChipDualCore => Get(nameof(ChipDualCore));
    public string ChipSinglePos => Get(nameof(ChipSinglePos));
    public string ChipSingleAudio => Get(nameof(ChipSingleAudio));
    public string ChipTriple => Get(nameof(ChipTriple));
    public string ChipQuad => Get(nameof(ChipQuad));
    public string ChipDualArithmetic => Get(nameof(ChipDualArithmetic));

    // Home
    public string HomeKpiDPrime => Get(nameof(HomeKpiDPrime));
    public string HomeKpiAccuracy => Get(nameof(HomeKpiAccuracy));
    public string HomeKpiBlocks => Get(nameof(HomeKpiBlocks));
    public string ModalitySectionTitle => Get(nameof(ModalitySectionTitle));
    public string ProtocolSectionTitle => Get(nameof(ProtocolSectionTitle));
    public string PresetStandard => Get(nameof(PresetStandard));
    public string PresetLures => Get(nameof(PresetLures));
    public string PresetAutoSpeed => Get(nameof(PresetAutoSpeed));
    public string TutorialCardTitle => Get(nameof(TutorialCardTitle));
    public string TutorialCardSubtitle => Get(nameof(TutorialCardSubtitle));
    public string TutorialButton => Get(nameof(TutorialButton));

    // Game
    public string PauseLabel => Get(nameof(PauseLabel));
    public string ResumeLabel => Get(nameof(ResumeLabel));
    public string GameKeyboardHint => Get(nameof(GameKeyboardHint));

    // Summary
    public string SummaryTitle => Get(nameof(SummaryTitle));
    public string SummaryLureTitle => Get(nameof(SummaryLureTitle));
    public string SummaryAccuracyLabel => Get(nameof(SummaryAccuracyLabel));
    public string SummaryDPrimeLabel => Get(nameof(SummaryDPrimeLabel));
    public string SummaryReactionLabel => Get(nameof(SummaryReactionLabel));
    public string SummaryBreakdownTitle => Get(nameof(SummaryBreakdownTitle));
    public string SummaryTimelineTitle => Get(nameof(SummaryTimelineTitle));
    public string SummaryTimelineLegend => Get(nameof(SummaryTimelineLegend));

    // Stats
    public string StatsHeaderEyebrow => Get(nameof(StatsHeaderEyebrow));
    public string StatsHeaderTitle => Get(nameof(StatsHeaderTitle));
    public string StatsFilterAll => Get(nameof(StatsFilterAll));
    public string StatsKpiPeakN => Get(nameof(StatsKpiPeakN));
    public string StatsKpiAvgDPrime => Get(nameof(StatsKpiAvgDPrime));
    public string StatsKpiAccuracy => Get(nameof(StatsKpiAccuracy));
    public string StatsKpiBestStreak => Get(nameof(StatsKpiBestStreak));
    public string StatsGlobalLureTitle => Get(nameof(StatsGlobalLureTitle));
    public string StatsChartTitle => Get(nameof(StatsChartTitle));
    public string StatsHeatmapTitle => Get(nameof(StatsHeatmapTitle));
    public string StatsExportTitle => Get(nameof(StatsExportTitle));
    public string StatsExportCsv => Get(nameof(StatsExportCsv));
    public string StatsExportJson => Get(nameof(StatsExportJson));
    public string StatsImportJson => Get(nameof(StatsImportJson));
    public string StatsShare => Get(nameof(StatsShare));
    public string StatsAchievementsTitle => Get(nameof(StatsAchievementsTitle));
    public string StatsRecentSessionsTitle => Get(nameof(StatsRecentSessionsTitle));
    public string StatsHistoryTapHint => Get(nameof(StatsHistoryTapHint));

    // Settings
    public string SettingsHeaderEyebrow => Get(nameof(SettingsHeaderEyebrow));
    public string SettingsHeaderTitle => Get(nameof(SettingsHeaderTitle));
    public string SettingsActiveProfile => Get(nameof(SettingsActiveProfile));
    public string SettingsSelectProfileTitle => Get(nameof(SettingsSelectProfileTitle));
    public string SettingsNewProfilePlaceholder => Get(nameof(SettingsNewProfilePlaceholder));
    public string SettingsAudioSection => Get(nameof(SettingsAudioSection));
    public string SettingsAudioPackTitle => Get(nameof(SettingsAudioPackTitle));
    public string SettingsSfxLabel => Get(nameof(SettingsSfxLabel));
    public string SettingsVisualOverlayLabel => Get(nameof(SettingsVisualOverlayLabel));
    public string SettingsSilentModeLabel => Get(nameof(SettingsSilentModeLabel));
    public string SettingsHapticsLabel => Get(nameof(SettingsHapticsLabel));
    public string SettingsEngineSection => Get(nameof(SettingsEngineSection));
    public string SettingsAdaptiveLabel => Get(nameof(SettingsAdaptiveLabel));
    public string SettingsAutoSpeedLabel => Get(nameof(SettingsAutoSpeedLabel));
    public string SettingsRealtimeFeedbackLabel => Get(nameof(SettingsRealtimeFeedbackLabel));
    public string SettingsGrid4x4Label => Get(nameof(SettingsGrid4x4Label));
    public string SettingsInputThemeSection => Get(nameof(SettingsInputThemeSection));
    public string SettingsLanguageLabel => Get(nameof(SettingsLanguageLabel));
    public string SettingsThemeLabel => Get(nameof(SettingsThemeLabel));
    public string SettingsSaveButton => Get(nameof(SettingsSaveButton));
    public string SettingsTestAudioButton => Get(nameof(SettingsTestAudioButton));
    public string SettingsCreateProfileButton => Get(nameof(SettingsCreateProfileButton));

    // Tutorial
    public string TutorialEyebrow => Get(nameof(TutorialEyebrow));
    public string TutorialHeadline => Get(nameof(TutorialHeadline));
    public string TutorialStep1Title => Get(nameof(TutorialStep1Title));
    public string TutorialStep1Body => Get(nameof(TutorialStep1Body));
    public string TutorialStep2Title => Get(nameof(TutorialStep2Title));
    public string TutorialStep2Body => Get(nameof(TutorialStep2Body));
    public string TutorialStep3Title => Get(nameof(TutorialStep3Title));
    public string TutorialStep3Body => Get(nameof(TutorialStep3Body));
    public string TutorialAdaptiveTip => Get(nameof(TutorialAdaptiveTip));
    public string TutorialBackButton => Get(nameof(TutorialBackButton));
    public string TutorialStartPracticeButton => Get(nameof(TutorialStartPracticeButton));
}

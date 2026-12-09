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
    private static readonly ResourceManager ResourceManager =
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

    // Propiedades tipadas para bindings compilados en XAML (x:DataType)
    public string TabTrain => Get(nameof(TabTrain));
    public string TabStats => Get(nameof(TabStats));
    public string TabSettings => Get(nameof(TabSettings));
    public string ModalitySectionTitle => Get(nameof(ModalitySectionTitle));
    public string ProtocolSectionTitle => Get(nameof(ProtocolSectionTitle));
    public string PresetStandard => Get(nameof(PresetStandard));
    public string PresetLures => Get(nameof(PresetLures));
    public string PresetAutoSpeed => Get(nameof(PresetAutoSpeed));
    public string TutorialCardTitle => Get(nameof(TutorialCardTitle));
    public string TutorialCardSubtitle => Get(nameof(TutorialCardSubtitle));
    public string TutorialButton => Get(nameof(TutorialButton));
    public string PauseLabel => Get(nameof(PauseLabel));
    public string ResumeLabel => Get(nameof(ResumeLabel));
    public string GameKeyboardHint => Get(nameof(GameKeyboardHint));
    public string StatsHeaderEyebrow => Get(nameof(StatsHeaderEyebrow));
    public string StatsHeaderTitle => Get(nameof(StatsHeaderTitle));
    public string SettingsHeaderEyebrow => Get(nameof(SettingsHeaderEyebrow));
    public string SettingsHeaderTitle => Get(nameof(SettingsHeaderTitle));
    public string SettingsActiveProfile => Get(nameof(SettingsActiveProfile));
    public string SettingsAudioSection => Get(nameof(SettingsAudioSection));
    public string SettingsEngineSection => Get(nameof(SettingsEngineSection));
    public string SettingsInputThemeSection => Get(nameof(SettingsInputThemeSection));
    public string SettingsLanguageLabel => Get(nameof(SettingsLanguageLabel));
    public string SettingsSaveButton => Get(nameof(SettingsSaveButton));
    public string SettingsTestAudioButton => Get(nameof(SettingsTestAudioButton));
    public string SettingsCreateProfileButton => Get(nameof(SettingsCreateProfileButton));
    public string SummaryAccuracyLabel => Get(nameof(SummaryAccuracyLabel));
    public string SummaryDPrimeLabel => Get(nameof(SummaryDPrimeLabel));
    public string SummaryReactionLabel => Get(nameof(SummaryReactionLabel));
    public string SummaryBreakdownTitle => Get(nameof(SummaryBreakdownTitle));
    public string SummaryTimelineTitle => Get(nameof(SummaryTimelineTitle));
}

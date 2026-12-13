using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Presentation.Services;

namespace NBack.App.Views;

public partial class TutorialPage : ContentPage
{
    private readonly AppStateService _appState;

    public TutorialPage(AppStateService appState)
    {
        InitializeComponent();
        _appState = appState;
        BindingContext = LocalizedStrings.Current;
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("..");
    }

    private async void OnStartPracticeClicked(object? sender, EventArgs e)
    {
        _appState.IsTutorialSession = true;
        _appState.PendingSessionConfig = SessionConfig.CreateTutorial();
        await Shell.Current.GoToAsync("../game");
    }
}

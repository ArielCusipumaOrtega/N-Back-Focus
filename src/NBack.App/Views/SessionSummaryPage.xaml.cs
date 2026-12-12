using NBack.App.ViewModels;

namespace NBack.App.Views;

public partial class SessionSummaryPage : ContentPage
{
    private readonly SummaryViewModel _viewModel;

    public SessionSummaryPage(SummaryViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadFromLastSession();
        _viewModel.ActivateKeyboard();
        _viewModel.StartGuidedRestTimerIfNeeded(Dispatcher);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.DeactivateKeyboard();
    }
}

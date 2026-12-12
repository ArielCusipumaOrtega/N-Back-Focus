using NBack.App.Controls;
using NBack.Presentation.ViewModels;

namespace NBack.App.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;
    private readonly DailyGoalRingDrawable _goalRingDrawable = new();

    public HomePage(HomeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        DailyGoalRingView.Drawable = _goalRingDrawable;
        _viewModel.GoalRingUpdated += OnGoalRingUpdated;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
        _viewModel.ActivateKeyboard();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.DeactivateKeyboard();
    }

    private void OnGoalRingUpdated(int completed, int goal, bool isDark)
    {
        _goalRingDrawable.CompletedBlocks = completed;
        _goalRingDrawable.DailyGoalBlocks = goal;
        _goalRingDrawable.IsDarkTheme = isDark;
        DailyGoalRingView.Invalidate();
    }
}

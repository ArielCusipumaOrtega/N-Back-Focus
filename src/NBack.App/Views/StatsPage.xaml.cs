using NBack.App.ViewModels;

namespace NBack.App.Views;

public partial class StatsPage : ContentPage
{
    private readonly StatsViewModel _viewModel;

    public StatsPage(StatsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        _viewModel.RequestChartsInvalidate += OnChartsInvalidate;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private void OnChartsInvalidate()
    {
        ProgressChartView.Invalidate();
        HeatmapView.Invalidate();
    }

    private void OnProgressChartTouch(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0 && _viewModel.ProgressDrawable.UpdateSelection(e.Touches[0]))
            ProgressChartView.Invalidate();
    }

    private void OnProgressChartHover(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0 && _viewModel.ProgressDrawable.UpdateSelection(e.Touches[0]))
            ProgressChartView.Invalidate();
    }

    private void OnProgressChartHoverEnd(object? sender, EventArgs e)
    {
        if (_viewModel.ProgressDrawable.ClearSelection())
            ProgressChartView.Invalidate();
    }

    private void OnHeatmapTouch(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0 && _viewModel.HeatmapDrawable.UpdateSelection(e.Touches[0]))
            HeatmapView.Invalidate();
    }

    private void OnHeatmapHover(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0 && _viewModel.HeatmapDrawable.UpdateSelection(e.Touches[0]))
            HeatmapView.Invalidate();
    }

    private void OnHeatmapHoverEnd(object? sender, EventArgs e)
    {
        if (_viewModel.HeatmapDrawable.ClearSelection())
            HeatmapView.Invalidate();
    }

    private async void OnHistoryRowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: HistoryRowDisplay row })
        {
            await _viewModel.OpenSessionDetailCommand.ExecuteAsync(row.SessionId);
        }
    }
}

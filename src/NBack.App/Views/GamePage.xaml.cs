using NBack.App.Controls;
using NBack.Core.Models;
using NBack.Presentation.Abstractions;
using NBack.Presentation.ViewModels;

namespace NBack.App.Views;

public partial class GamePage : ContentPage
{
    private readonly GameViewModel _viewModel;
    private readonly NBackBoardDrawable _boardDrawable = new();

    public GamePage(GameViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        BoardView.Drawable = _boardDrawable;
        _viewModel.BoardSnapshotUpdated += OnBoardSnapshotUpdated;
        _viewModel.RequestButtonPulse += OnButtonPulse;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.InitializeAndStartAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Cleanup();
    }

    private void OnBoardSnapshotUpdated(BoardVisualSnapshot snapshot)
    {
        _boardDrawable.ApplySnapshot(snapshot);
        BoardView.Invalidate();
    }

    private async void OnButtonPulse(StimulusModality modality)
    {
        Button? target = modality switch
        {
            StimulusModality.Position => PosBtn,
            StimulusModality.Audio => AudioBtn,
            StimulusModality.Color => ColorBtn,
            StimulusModality.Shape => ShapeBtn,
            StimulusModality.Arithmetic => ArithBtn,
            _ => null
        };

        if (target is null || !target.IsVisible)
            return;

        try
        {
            await target.ScaleToAsync(0.95, 55, Easing.CubicOut);
            await target.ScaleToAsync(1.0, 95, Easing.SpringOut);
        }
        catch
        {
            // Ignorar si la vista se desmonta durante la animación
        }
    }
}

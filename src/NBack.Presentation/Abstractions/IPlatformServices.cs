using NBack.Core.Models;

namespace NBack.Presentation.Abstractions;

public interface INavigationService
{
    Task GoToAsync(string route);
}

public interface IFrameLoop : IDisposable
{
    void Start();
    void Stop();
}

public interface IUiDispatcher
{
    void BeginInvokeOnMainThread(Action action);
    Task InvokeOnMainThreadAsync(Func<Task> action);
    IFrameLoop CreateFrameLoop(TimeSpan interval, Action tick);
}

public interface IDevicePlatformService
{
    bool IsDarkTheme { get; }
    void ApplyTheme(string themeMode);
    void SetKeepScreenOn(bool enabled);
    void PerformHapticClick(bool enabled);
}

public sealed record BoardVisualSnapshot(
    bool IsDarkTheme,
    bool Grid4x4,
    bool PositionModalityActive,
    bool ShowVisualAudioGlyph,
    SessionState State,
    int CountdownSeconds,
    bool IsStimulusVisible,
    double StimulusProgress,
    int? ActivePosition,
    int? ActiveColorIndex,
    int? ActiveShapeIndex,
    string? ActiveAudioLabel,
    string? ActiveArithmeticExpression,
    double AudioPulseIntensity,
    double FeedbackBorderIntensity,
    string FeedbackBorderHex);

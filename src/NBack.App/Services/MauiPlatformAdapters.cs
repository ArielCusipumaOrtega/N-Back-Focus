using NBack.Presentation.Abstractions;

namespace NBack.App.Services;

public sealed class MauiNavigationService : INavigationService
{
    public Task GoToAsync(string route)
    {
        return Shell.Current is not null
            ? Shell.Current.GoToAsync(route)
            : Task.CompletedTask;
    }
}

public sealed class MauiUiDispatcher : IUiDispatcher
{
    public void BeginInvokeOnMainThread(Action action) =>
        MainThread.BeginInvokeOnMainThread(action);

    public Task InvokeOnMainThreadAsync(Func<Task> action) =>
        MainThread.InvokeOnMainThreadAsync(action);

    public IFrameLoop CreateFrameLoop(TimeSpan interval, Action tick)
    {
        var dispatcher = Dispatcher.GetForCurrentThread()
            ?? Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("No se encontró un IDispatcher activo en el hilo de UI.");

        var timer = dispatcher.CreateTimer();
        timer.Interval = interval;
        timer.IsRepeating = true;
        return new MauiTimerFrameLoop(timer, tick);
    }

    private sealed class MauiTimerFrameLoop : IFrameLoop
    {
        private readonly IDispatcherTimer _timer;
        private readonly EventHandler _handler;

        public MauiTimerFrameLoop(IDispatcherTimer timer, Action tick)
        {
            _timer = timer;
            _handler = (_, _) => tick();
            _timer.Tick += _handler;
        }

        public void Start() => _timer.Start();
        public void Stop() => _timer.Stop();

        public void Dispose()
        {
            _timer.Stop();
            _timer.Tick -= _handler;
        }
    }
}

public sealed class MauiDevicePlatformService : IDevicePlatformService
{
    public bool IsDarkTheme => Application.Current?.RequestedTheme != AppTheme.Light;

    public void ApplyTheme(string themeMode)
    {
        if (Application.Current is null)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            Application.Current.UserAppTheme = themeMode switch
            {
                "Light" => AppTheme.Light,
                "System" => AppTheme.Unspecified,
                _ => AppTheme.Dark
            };
        });
    }

    public void SetKeepScreenOn(bool enabled)
    {
        try { DeviceDisplay.Current.KeepScreenOn = enabled; } catch { }
    }

    public void PerformHapticClick(bool enabled)
    {
        if (!enabled)
            return;

        try
        {
            if (HapticFeedback.Default.IsSupported)
                HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        }
        catch { }
    }
}

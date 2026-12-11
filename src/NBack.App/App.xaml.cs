using NBack.Presentation.Services;

namespace NBack.App;

public partial class App : Application
{
    private readonly KeyboardInputService _keyboard;

    public App(KeyboardInputService keyboard)
    {
        InitializeComponent();
        _keyboard = keyboard;
        UserAppTheme = AppTheme.Dark; // Obsidian Focus por defecto
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell())
        {
            Title = "N-Back Focus"
        };

#if WINDOWS
        window.Width = 1040;
        window.Height = 780;
        window.MinimumWidth = 640;
        window.MinimumHeight = 640;

        window.HandlerChanged += (_, _) =>
        {
            if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window nativeWindow &&
                nativeWindow.Content is Microsoft.UI.Xaml.UIElement rootElement)
            {
                rootElement.PreviewKeyDown -= OnWindowsPreviewKeyDown;
                rootElement.PreviewKeyDown += OnWindowsPreviewKeyDown;
            }
        };
#endif

        return window;
    }

#if WINDOWS
    private void OnWindowsPreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        // No interceptar teclas mientras el usuario escribe en un campo de texto
        if (e.OriginalSource is Microsoft.UI.Xaml.Controls.TextBox)
            return;

        string? normalized = e.Key switch
        {
            global::Windows.System.VirtualKey.Space => "Space",
            global::Windows.System.VirtualKey.Escape => "Escape",
            global::Windows.System.VirtualKey.Enter => "Enter",
            >= global::Windows.System.VirtualKey.A and <= global::Windows.System.VirtualKey.Z => e.Key.ToString(),
            _ => null
        };

        if (normalized is not null)
        {
            _keyboard.DispatchKey(normalized);
        }
    }
#endif
}

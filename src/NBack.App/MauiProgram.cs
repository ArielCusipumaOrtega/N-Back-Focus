using Microsoft.Extensions.Logging;
using NBack.App.Services;
using NBack.App.ViewModels;
using NBack.App.Views;
using NBack.Audio.Abstractions;
using NBack.Data.Database;
using NBack.Data.Export;
using NBack.Data.Repositories;
using NBack.Presentation.Abstractions;
using NBack.Presentation.Services;
using NBack.Presentation.ViewModels;
using Plugin.Maui.Audio;

namespace NBack.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .AddAudio()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // Base de datos local-first SQLite en AppDataDirectory
        string dbPath = Path.Combine(FileSystem.AppDataDirectory, "nback_focus.db");
        var database = new SqliteDatabase(dbPath);
        builder.Services.AddSingleton(database);
        builder.Services.AddSingleton<INBackRepository, SqliteNBackRepository>();
        builder.Services.AddSingleton<DataExportService>();

        // Adaptadores de plataforma MAUI
        builder.Services.AddSingleton<INavigationService, MauiNavigationService>();
        builder.Services.AddSingleton<IUiDispatcher, MauiUiDispatcher>();
        builder.Services.AddSingleton<IDevicePlatformService, MauiDevicePlatformService>();

        // Servicios de aplicación y audio
        builder.Services.AddSingleton<IAudioFeedbackService, MauiAudioService>();
        builder.Services.AddSingleton<KeyboardInputService>();
        builder.Services.AddSingleton(sp => new AppStateService(
            sp.GetRequiredService<INBackRepository>(),
            sp.GetRequiredService<IDevicePlatformService>(),
            ct => database.InitializeAsync(ct)));

        // ViewModels (Presentation + App)
        builder.Services.AddSingleton<HomeViewModel>();
        builder.Services.AddTransient<GameViewModel>();
        builder.Services.AddTransient<SummaryViewModel>();
        builder.Services.AddSingleton<StatsViewModel>();
        builder.Services.AddSingleton<SettingsViewModel>();

        // Views
        builder.Services.AddSingleton<HomePage>();
        builder.Services.AddTransient<GamePage>();
        builder.Services.AddTransient<SessionSummaryPage>();
        builder.Services.AddSingleton<StatsPage>();
        builder.Services.AddSingleton<SettingsPage>();
        builder.Services.AddTransient<TutorialPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}

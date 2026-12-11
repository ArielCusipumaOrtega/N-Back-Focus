using NBack.App.Views;

namespace NBack.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        Routing.RegisterRoute("game", typeof(GamePage));
        Routing.RegisterRoute("summary", typeof(SessionSummaryPage));
        Routing.RegisterRoute("tutorial", typeof(TutorialPage));
    }
}

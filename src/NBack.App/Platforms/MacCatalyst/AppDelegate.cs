using Foundation;
using ObjCRuntime;
using UIKit;
using NBack.Presentation.Services;

namespace NBack.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	private UIKeyCommand[]? _keyCommands;

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	public override UIKeyCommand[] KeyCommands => _keyCommands ??= BuildKeyCommands();

	private static UIKeyCommand[] BuildKeyCommands()
	{
		var commands = new List<UIKeyCommand>
		{
			CreateCommand(" ", "Space"),
			CreateCommand(UIKeyCommand.Escape, "Escape"),
			CreateCommand("\r", "Enter")
		};

		for (char c = 'a'; c <= 'z'; c++)
		{
			commands.Add(CreateCommand(c.ToString(), char.ToUpperInvariant(c).ToString()));
		}

		return commands.ToArray();
	}

	private static UIKeyCommand CreateCommand(string input, string normalizedKey)
	{
		var cmd = UIKeyCommand.Create(
			new NSString(input),
			0,
			new Selector("handleHardwareKey:"),
			new NSString(normalizedKey));
		cmd.WantsPriorityOverSystemBehavior = false;
		return cmd;
	}

	[Export("handleHardwareKey:")]
	private void HandleHardwareKey(UIKeyCommand command)
	{
		if (command.PropertyList is NSString keyStr)
		{
			var keyboard = IPlatformApplication.Current?.Services.GetService<KeyboardInputService>();
			keyboard?.DispatchKey(keyStr.ToString());
		}
	}
}

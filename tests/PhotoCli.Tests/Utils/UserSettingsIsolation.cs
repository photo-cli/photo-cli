using System.Runtime.CompilerServices;

namespace PhotoCli.Tests.Utils;

/// <summary>
/// Points the user settings file into the test output folder before any test runs, so tests never read or write the settings of the user running them.
/// </summary>
internal static class UserSettingsIsolation
{
	public static string UserSettingsFilePath { get; } = Path.Combine(AppContext.BaseDirectory, "user-settings", "appsettings.json");

#pragma warning disable CA2255 // ModuleInitializer is meant for applications; a test assembly needs it to isolate the environment before the first test.
	[ModuleInitializer]
#pragma warning restore CA2255
	internal static void Initialize()
	{
		Environment.SetEnvironmentVariable(AppSettingsLocation.UserSettingsFileEnvironmentKey, UserSettingsFilePath);
		if (File.Exists(UserSettingsFilePath))
			File.Delete(UserSettingsFilePath);
	}
}

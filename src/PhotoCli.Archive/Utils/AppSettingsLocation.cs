using System.IO.Abstractions;

namespace PhotoCli.Archive.Utils;

/// <summary>
/// Where photo-cli reads its settings from and where the settings verb saves them.
/// </summary>
public static class AppSettingsLocation
{
	/// <summary>
	/// Points the user settings file elsewhere, for example to a container volume.
	/// </summary>
	public const string UserSettingsFileEnvironmentKey = "PHOTO_CLI_SETTINGS_FILE";

	private const string UserSettingsFolderName = "photo-cli";
	private const string XdgConfigHomeEnvironmentKey = "XDG_CONFIG_HOME";

	/// <summary>
	/// Default settings shipped next to the executable. Only read, never written: the dotnet tool store and Homebrew install every version in its own folder,
	/// which an upgrade replaces and the user may not be able to write to.
	/// </summary>
	public static string DefaultSettingsFilePath => Path.Combine(AppContext.BaseDirectory, Constants.AppSettingsFileName);

	/// <summary>
	/// Settings saved by the settings verb: <see cref="UserSettingsFileEnvironmentKey"/> when set, otherwise <c>photo-cli/appsettings.json</c> in the user's
	/// configuration folder: <c>$XDG_CONFIG_HOME</c> or <c>~/.config</c> on macOS and Linux, <c>%APPDATA%</c> on Windows.
	/// <see cref="DefaultSettingsFilePath"/> when the user has no home folder.
	/// </summary>
	public static string UserSettingsFilePath
	{
		get
		{
			var overridePath = Environment.GetEnvironmentVariable(UserSettingsFileEnvironmentKey);
			if (overridePath.IsPresent())
				return Path.GetFullPath(overridePath);

			var configFolder = UserConfigFolder();
			return configFolder != null ? Path.Combine(configFolder, UserSettingsFolderName, Constants.AppSettingsFileName) : DefaultSettingsFilePath;
		}
	}

	/// <summary>
	/// The settings file in use: the user settings file once the settings verb has saved one, otherwise the shipped defaults.
	/// The user settings file holds every setting, so it replaces the defaults instead of being layered over them (configuration merges arrays by index).
	/// </summary>
	public static string SettingsFilePath(IFileSystem fileSystem)
	{
		var userSettingsFilePath = UserSettingsFilePath;
		return fileSystem.File.Exists(userSettingsFilePath) ? userSettingsFilePath : DefaultSettingsFilePath;
	}

	/// <summary>
	/// Configuration of every verb: environment variables, overridden by the settings file in use.
	/// </summary>
	public static IConfigurationRoot BuildConfiguration(IFileSystem fileSystem)
	{
		return new ConfigurationBuilder()
			.AddEnvironmentVariables()
			.AddJsonFile(SettingsFilePath(fileSystem), true)
			.Build();
	}

	private static string? UserConfigFolder()
	{
		if (OperatingSystem.IsWindows())
		{
			var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);
			return applicationData.IsPresent() ? applicationData : null;
		}

		var xdgConfigHome = Environment.GetEnvironmentVariable(XdgConfigHomeEnvironmentKey);
		if (xdgConfigHome.IsPresent() && Path.IsPathRooted(xdgConfigHome))
			return xdgConfigHome;

		// .NET's ApplicationData is ~/Library/Application Support on macOS; command line tools keep their settings in ~/.config there too.
		var userHomeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
		return userHomeDirectory.IsPresent() ? Path.Combine(userHomeDirectory, ".config") : null;
	}
}

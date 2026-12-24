using System.Runtime.InteropServices;

namespace PhotoCli.Tests.UnitTests.Services;

public class AppSettingsLocationUnitTests
{
	[Fact]
	public void UserSettingsFilePath_GivenEnvironmentVariable_ShouldUseIt()
	{
		AppSettingsLocation.UserSettingsFilePath.Should().Be(UserSettingsIsolation.UserSettingsFilePath);
	}

	[Fact]
	public void UserSettingsFilePath_WithoutEnvironmentVariable_ShouldBeInTheConfigFolderOfTheUser()
	{
		var expectedFolder = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
			? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
			: Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } xdgConfigHome && Path.IsPathRooted(xdgConfigHome)
				? xdgConfigHome
				: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

		var actual = WithEnvironmentVariable(AppSettingsLocation.UserSettingsFileEnvironmentKey, null, () => AppSettingsLocation.UserSettingsFilePath);

		actual.Should().Be(Path.Combine(expectedFolder, "photo-cli", "appsettings.json"));
		actual.Should().NotStartWith(AppContext.BaseDirectory);
	}

	[Fact]
	public void UserSettingsFilePath_GivenXdgConfigHome_ShouldUseItOnMacOsAndLinux()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return;

		var xdgConfigHome = Path.Combine(Path.GetTempPath(), "xdg-config");
		var actual = WithEnvironmentVariable(AppSettingsLocation.UserSettingsFileEnvironmentKey, null,
			() => WithEnvironmentVariable("XDG_CONFIG_HOME", xdgConfigHome, () => AppSettingsLocation.UserSettingsFilePath));

		actual.Should().Be(Path.Combine(xdgConfigHome, "photo-cli", "appsettings.json"));
	}

	[Fact]
	public void SettingsFilePath_GivenUserSettingsFile_ShouldUseItInsteadOfTheDefaults()
	{
		var fileSystem = new MockFileSystem();
		fileSystem.AddFile(AppSettingsLocation.DefaultSettingsFilePath, new MockFileData("{}"));
		fileSystem.AddFile(AppSettingsLocation.UserSettingsFilePath, new MockFileData("{}"));

		AppSettingsLocation.SettingsFilePath(fileSystem).Should().Be(AppSettingsLocation.UserSettingsFilePath);
	}

	[Fact]
	public void SettingsFilePath_WithoutUserSettingsFile_ShouldUseTheShippedDefaults()
	{
		var fileSystem = new MockFileSystem();
		fileSystem.AddFile(AppSettingsLocation.DefaultSettingsFilePath, new MockFileData("{}"));

		AppSettingsLocation.SettingsFilePath(fileSystem).Should().Be(AppSettingsLocation.DefaultSettingsFilePath);
	}

	private static T WithEnvironmentVariable<T>(string key, string? value, Func<T> action)
	{
		var previous = Environment.GetEnvironmentVariable(key);
		Environment.SetEnvironmentVariable(key, value);
		try
		{
			return action();
		}
		finally
		{
			Environment.SetEnvironmentVariable(key, previous);
		}
	}
}

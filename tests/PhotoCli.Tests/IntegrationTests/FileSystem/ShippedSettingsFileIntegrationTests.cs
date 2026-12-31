using Microsoft.Extensions.Configuration;

namespace PhotoCli.Tests.IntegrationTests.FileSystem;

public class ShippedSettingsFileIntegrationTests
{
	/// <summary>A key that isn't a property of <see cref="ToolOptionsRaw"/> is ignored without a message, and editing its value has no effect.</summary>
	[Fact]
	public void EveryKey_ShouldBeASettingThatIsRead()
	{
		using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Constants.AppSettingsFileName)));

		var keys = settings.RootElement.EnumerateObject().Select(property => property.Name);

		keys.Should().NotBeEmpty().And.BeSubsetOf(typeof(ToolOptionsRaw).GetProperties().Select(property => property.Name));
	}

	/// <summary>
	/// The file next to the executable is for finding the names of the settings: without it, or without one of its keys, photo-cli must do the same. An application
	/// that references the archive library has no such file.
	/// </summary>
	[Fact]
	public void EveryValue_ShouldBeTheBuiltInDefault()
	{
		var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, Constants.AppSettingsFileName)).Build();

		var shipped = new ToolOptions(configuration.Get<ToolOptionsRaw>()!);

		shipped.Should().BeEquivalentTo(ToolOptions.Default());
	}
}

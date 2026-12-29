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
}

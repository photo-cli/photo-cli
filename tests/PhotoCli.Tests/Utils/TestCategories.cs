namespace PhotoCli.Tests.Utils;

/// <summary>
/// Trait names and values to filter tests with, e.g. <c>dotnet test --filter "Category!=LiveApi"</c>.
/// </summary>
public static class TestCategories
{
	public const string Category = "Category";

	/// <summary>
	/// Calls a real reverse geocode service: needs network access and, for most providers, an API key, and can fail when the service is down or rate limited.
	/// </summary>
	public const string LiveApi = "LiveApi";
}

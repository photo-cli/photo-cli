namespace PhotoCli.Tests.IntegrationTests.HttpClientTests;

[Trait(TestCategories.Category, TestCategories.LiveApi)]
public class LocationIqReverseGeocodeServiceHttpClientTests : IClassFixture<SetEnvironmentVariablesFromLaunchSettingsFixture>
{
	[Fact]
	public async Task Service_Response_Valid()
	{
		const string apiKeyEnvironmentVariableName = "PHOTO_CLI_LOCATIONIQ_API_KEY";
		var apiKey = Environment.GetEnvironmentVariable(apiKeyEnvironmentVariableName);
		apiKey.Should().NotBeNull("{0} environment variable not set", apiKeyEnvironmentVariableName);
		var apiKeyStore = new ApiKeyStore { LocationIq = apiKey };
		var reverseGeocodeCacheMock = new Mock<IReverseGeocodeCache<OpenStreetMapResponse>>();

		reverseGeocodeCacheMock.Setup(s => s
			.TryGet(It.IsAny<ReverseGeocodeRequest>(), ReverseGeocodeProvider.OpenStreetMapFoundation))
			.ReturnsAsync(new ReverseGeocodeCacheResult<OpenStreetMapResponse>(false, null));

		var sut = new LocationIqReverseGeocodeService(CreateHttpClient(), NullLogger<LocationIqReverseGeocodeService>.Instance, apiKeyStore, reverseGeocodeCacheMock.Object, StatisticsFakes.Empty());
		var coordinate = CoordinateFakes.Ankara();
		var openStreetMapRequest = new ReverseGeocodeRequest(coordinate);
		var openStreetMapResponse = await sut.SerializeFullResponse(openStreetMapRequest);
		openStreetMapResponse.Verify();
	}

	private static HttpClient CreateHttpClient()
	{
		Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
		return new HttpClient
		{
			BaseAddress = new Uri("https://us1.locationiq.com/v1/reverse.php/"),
			DefaultRequestHeaders =
			{
				UserAgent = { UserAgent.Instance() },
			}
		};
	}
}

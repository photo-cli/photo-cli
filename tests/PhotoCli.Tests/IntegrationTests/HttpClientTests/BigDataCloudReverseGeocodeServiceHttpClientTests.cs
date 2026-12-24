namespace PhotoCli.Tests.IntegrationTests.HttpClientTests;

[Trait(TestCategories.Category, TestCategories.LiveApi)]
public class BigDataCloudReverseGeocodeServiceHttpClientTests : IClassFixture<SetEnvironmentVariablesFromLaunchSettingsFixture>
{
	[Fact]
	public async Task Response_Serialization_Verify()
	{
		const string apiKeyEnvironmentVariableName = "PHOTO_CLI_BIG_DATA_CLOUD_API_KEY";
		var apiKey = Environment.GetEnvironmentVariable(apiKeyEnvironmentVariableName);
		apiKey.Should().NotBeNull("{0} environment variable not set", apiKeyEnvironmentVariableName);
		var apiKeyStore = new ApiKeyStore { BigDataCloud = apiKey };
		var reverseGeocodeCacheMock = new Mock<IReverseGeocodeCache<BigDataCloudResponse>>();

		reverseGeocodeCacheMock.Setup(s => s
			.TryGet(It.IsAny<ReverseGeocodeRequest>(), ReverseGeocodeProvider.BigDataCloud))
			.ReturnsAsync(new ReverseGeocodeCacheResult<BigDataCloudResponse>(false, null));

		var sut = new BigDataCloudReverseGeocodeService(BigDataCloudRealHttpClient(), NullLogger<BigDataCloudReverseGeocodeService>.Instance, apiKeyStore, reverseGeocodeCacheMock.Object, StatisticsFakes.Empty());
		var bigDataCloudRequest = new ReverseGeocodeRequest(CoordinateFakes.Ankara(), "tr");
		var bigDataCloudResponse = await sut.SerializeFullResponse(bigDataCloudRequest);
		bigDataCloudResponse.Verify();
	}

	private static HttpClient BigDataCloudRealHttpClient()
	{
		Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
		return new HttpClient
		{
			BaseAddress = new Uri("https://api.bigdatacloud.net/data/reverse-geocode/"),
			DefaultRequestHeaders = { UserAgent = { UserAgent.Instance() } }
		};
	}
}

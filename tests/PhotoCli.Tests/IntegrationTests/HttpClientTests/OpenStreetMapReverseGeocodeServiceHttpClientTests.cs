namespace PhotoCli.Tests.IntegrationTests.HttpClientTests;

[Trait(TestCategories.Category, TestCategories.LiveApi)]
public class OpenStreetMapReverseGeocodeServiceHttpClientTests
{
	[Fact]
	public async Task Service_Response_Valid()
	{
		var coordinateCacheMock = new Mock<IReverseGeocodeCache<OpenStreetMapResponse>>();

		coordinateCacheMock.Setup(s => s
			.TryGet(It.IsAny<ReverseGeocodeRequest>(), ReverseGeocodeProvider.OpenStreetMapFoundation))
			.ReturnsAsync(new ReverseGeocodeCacheResult<OpenStreetMapResponse>(false, null));

		var sut = new OpenStreetMapFoundationReverseGeocodeService(OpenStreetMapRealHttpClient(), NullLogger<OpenStreetMapFoundationReverseGeocodeService>.Instance, coordinateCacheMock.Object,
			StatisticsFakes.Empty());

		var openStreetMapRequest = new ReverseGeocodeRequest(CoordinateFakes.Ankara());
		var openStreetMapResponse = await sut.SerializeFullResponse(openStreetMapRequest);
		openStreetMapResponse.Verify();
	}

	private static HttpClient OpenStreetMapRealHttpClient()
	{
		Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
		return new HttpClient
		{
			BaseAddress = new Uri("https://nominatim.openstreetmap.org/reverse"),
			DefaultRequestHeaders = { UserAgent = { UserAgent.Instance() } }
		};
	}
}

namespace PhotoCli.Archive.Services.Implementations.ReverseGeocodes;

public class LocationIqReverseGeocodeService : OpenStreetMapReverseGeocodeServiceBase, ILocationIqReverseGeocodeService
{
	private readonly ApiKeyStore _apiKeyStore;

	public LocationIqReverseGeocodeService(HttpClient httpClient, ILogger<LocationIqReverseGeocodeService> logger, ApiKeyStore apiKeyStore,
		IReverseGeocodeCache<OpenStreetMapResponse> reverseGeocodeCache, Statistics statistics)
		: base(httpClient, logger, reverseGeocodeCache, statistics)
	{
		_apiKeyStore = apiKeyStore;
	}

	protected override ReverseGeocodeProvider Provider => ReverseGeocodeProvider.LocationIq;

	protected override string RequestUri(ReverseGeocodeRequest request)
	{
		_ = _apiKeyStore.LocationIq ?? throw new PhotoCliException($"{nameof(IReverseGeocodeOptions.LocationIqApiKey)} must be exists");
		return $"{base.RequestUri(request)}&key={_apiKeyStore.LocationIq}";
	}
}

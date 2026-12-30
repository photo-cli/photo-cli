namespace PhotoCli.Tests.UnitTests.Services;

/// <summary>
/// The CLI sets the culture of its only thread, an application that references the library runs it with the culture of the computer: the names of an archive and
/// the requests to the reverse geocode services mustn't depend on it.
/// </summary>
public class ArchiveCultureUnitTests
{
	private const string Address = "Italy";
	private static readonly DateTime TakenDate = new(2005, 12, 14, 14, 39, 47);

	/// <summary>Buddhist and Persian calendars, a decimal comma, a minus sign of its own, a time separator of its own.</summary>
	public static readonly TheoryData<string> Cultures = ["th-TH", "fa-IR", "ar-SA", "de-DE", "sv-SE", "fi-FI", "en-US"];

	private static Photo PhotoTaken() => PhotoFakes.WithSourcePathAndExifData("/source/photo.jpg", new ExifData(TakenDate, null, ToolOptionFakes.AddressSeparator) { ReverseGeocodes = [Address] });

	[Theory]
	[MemberData(nameof(Cultures))]
	public void SetArchiveFileName_InAnyCulture_ShouldNameTheFileByTheGregorianDate(string cultureName)
	{
		using var culture = new CultureScope(cultureName);
		var photo = PhotoTaken();
		photo.PhotoFile.Sha1Hash = "hash";
		var sut = new FileNamerService(Mock.Of<ISequentialNumberEnumeratorService>(), Mock.Of<IExifDataGrouperService>(), ToolOptionFakes.Create(), NullLogger<FileNamerService>.Instance);

		sut.SetArchiveFileName([photo]);

		photo.NewName.Should().Be("2005.12.14_14.39.47-hash");
	}

	[Theory]
	[MemberData(nameof(Cultures))]
	public void GroupFiles_InAnyCulture_ShouldNameTheFoldersByTheGregorianDate(string cultureName)
	{
		using var culture = new CultureScope(cultureName);
		var sut = new DirectoryGrouperService(new MockFileSystem(), ToolOptionFakes.Create(), NullLogger<DirectoryGrouperService>.Instance, ConsoleWriterFakes.Valid());

		string Folder(GroupByFolderType groupByFolderType) =>
			sut.GroupFiles([PhotoTaken()], "/source", FolderProcessType.FlattenAllSubFolders, groupByFolderType, false, false, false).Keys.Single().Replace('\\', '/');

		using (new AssertionScope())
		{
			Folder(GroupByFolderType.Year).Should().Be("2005");
			Folder(GroupByFolderType.YearMonth).Should().Be("2005/12");
			Folder(GroupByFolderType.YearMonthDay).Should().Be("2005/12/14");
		}
	}

	[Theory]
	[MemberData(nameof(Cultures))]
	public void Group_InAnyCulture_ShouldUseTheGregorianDate(string cultureName)
	{
		using var culture = new CultureScope(cultureName);
		var sut = new ExifDataGrouperService(ToolOptionFakes.Create(), NullLogger<ExifDataGrouperService>.Instance);

		string Name(NamingStyle namingStyle) => sut.Group([PhotoTaken()], namingStyle).Keys.Single();

		using (new AssertionScope())
		{
			Name(NamingStyle.Day).Should().Be("2005.12.14");
			Name(NamingStyle.DateTimeWithMinutes).Should().Be("2005.12.14_14.39");
			Name(NamingStyle.DateTimeWithSeconds).Should().Be("2005.12.14_14.39.47");
			Name(NamingStyle.DayAddress).Should().Be($"2005.12.14-{Address}");
			Name(NamingStyle.AddressDateTimeWithMinutes).Should().Be($"{Address}-2005.12.14_14.39");
			Name(NamingStyle.AddressDateTimeWithSeconds).Should().Be($"{Address}-2005.12.14_14.39.47");
		}
	}

	[Theory]
	[MemberData(nameof(Cultures))]
	public async Task ReverseGeocodeServices_InAnyCulture_ShouldSendTheCoordinateWithADecimalPoint(string cultureName)
	{
		using var culture = new CultureScope(cultureName);
		var request = new ReverseGeocodeRequest(new Coordinate(-33.9249, 18.4241));

		var bigDataCloud = await RequestedQuery(httpClient => new BigDataCloudReverseGeocodeService(httpClient, NullLogger<BigDataCloudReverseGeocodeService>.Instance,
			ApiKeyStoreFakes.BigDataCloudValid(), EmptyCache<BigDataCloudResponse>(), StatisticsFakes.Empty()).SerializeFullResponse(request));
		var googleMaps = await RequestedQuery(httpClient => new GoogleMapsReverseGeocodeService(httpClient, ApiKeyStoreFakes.GoogleMapsValid(),
			NullLogger<GoogleMapsReverseGeocodeService>.Instance, EmptyCache<GoogleMapsResponse>(), StatisticsFakes.Empty()).SerializeFullResponse(request));
		var openStreetMap = await RequestedQuery(httpClient => new OpenStreetMapFoundationReverseGeocodeService(httpClient,
			NullLogger<OpenStreetMapFoundationReverseGeocodeService>.Instance, EmptyCache<OpenStreetMapResponse>(), StatisticsFakes.Empty()).SerializeFullResponse(request));
		var locationIq = await RequestedQuery(httpClient => new LocationIqReverseGeocodeService(httpClient, NullLogger<LocationIqReverseGeocodeService>.Instance,
			ApiKeyStoreFakes.LocationIqValid(), EmptyCache<OpenStreetMapResponse>(), StatisticsFakes.Empty()).SerializeFullResponse(request));

		using (new AssertionScope())
		{
			bigDataCloud.Should().StartWith("?latitude=-33.9249&longitude=18.4241&");
			googleMaps.Should().StartWith("?latlng=-33.9249,18.4241&");
			openStreetMap.Should().Be("?format=json&lat=-33.9249&lon=18.4241");
			locationIq.Should().StartWith("?format=json&lat=-33.9249&lon=18.4241&");
		}
	}

	private static IReverseGeocodeCache<TResponse> EmptyCache<TResponse>()
	{
		var cache = new Mock<IReverseGeocodeCache<TResponse>>();
		cache.Setup(s => s.TryGet(It.IsAny<ReverseGeocodeRequest>(), It.IsAny<ReverseGeocodeProvider>())).ReturnsAsync(new ReverseGeocodeCacheResult<TResponse>(false, default));
		return cache.Object;
	}

	/// <summary>The query of the one request <paramref name="send"/> makes.</summary>
	private static async Task<string> RequestedQuery(Func<HttpClient, Task> send)
	{
		var (handler, httpClient) = MockHttpMessageHandler.WithResponse("{}");
		await send(httpClient);
		var sent = handler.Invocations.Single(i => i.Method.Name == "SendAsync").Arguments[0].Should().BeOfType<HttpRequestMessage>().Subject;
		return sent.RequestUri!.Query;
	}
}

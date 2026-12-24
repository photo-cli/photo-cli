using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PhotoCli.Archive.McpTools;

namespace PhotoCli.Tests.UnitTests;

public class ArchiveQueryMcpToolsUnitTests
{
	private readonly Mock<IDbService> _dbServiceMock = new(MockBehavior.Strict);
	private readonly Mock<IPhotoImageService> _photoImageServiceMock = new(MockBehavior.Strict);
	private ArchiveQueryMcpTools Sut => new(_dbServiceMock.Object, _photoImageServiceMock.Object);

	private void SetupImageServiceReturnsJpeg()
	{
		_photoImageServiceMock
			.Setup(s => s.LoadAndResize(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(PhotoImageResult.Success([1, 2, 3], "image/jpeg"));
	}

	#region ListPhotosByAlbumId

	[Fact]
	public async Task ListPhotosByAlbumId_GivenExistingAlbumId_ShouldReturnSerializedPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2021, 3, 10), 2),
		};
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(1, 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));

		var result = await Sut.ListPhotosByAlbumId(1);

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(2);
		deserialized![0].GetProperty("Path").GetString().Should().Be("1.jpg");
		deserialized[1].GetProperty("Path").GetString().Should().Be("2.jpg");
	}

	[Fact]
	public async Task ListPhotosByAlbumId_GivenNonExistingAlbumId_ShouldReturnNotFoundMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(99, 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ListPhotosByAlbumId(99);

		result.Should().Be("Album with id 99 not found.");
	}

	[Fact]
	public async Task ListPhotosByAlbumId_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(5, 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []));

		var result = await Sut.ListPhotosByAlbumId(5);

		result.Should().Be("Album with id 5 has invalid configuration.");
	}

	#endregion

	#region ListPhotosByAlbumName

	[Fact]
	public async Task ListPhotosByAlbumName_GivenExistingAlbumName_ShouldReturnSerializedPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1),
		};
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Vacation", 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));

		var result = await Sut.ListPhotosByAlbumName("Vacation");

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(1);
		deserialized![0].GetProperty("Path").GetString().Should().Be("1.jpg");
	}

	[Fact]
	public async Task ListPhotosByAlbumName_GivenNonExistingAlbumName_ShouldReturnNotFoundMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Ghost", 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ListPhotosByAlbumName("Ghost");

		result.Should().Be("Album with name 'Ghost' not found.");
	}

	[Fact]
	public async Task ListPhotosByAlbumName_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Broken", 501))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []));

		var result = await Sut.ListPhotosByAlbumName("Broken");

		result.Should().Be("Album with name 'Broken' has invalid configuration.");
	}

	#endregion

	#region ListPhotosByExactDate

	[Fact]
	public async Task ListPhotosByExactDate_GivenYearOnly_ShouldReturnMatchingPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 501)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByExactDate(2020);

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(2);
	}

	[Fact]
	public async Task ListPhotosByExactDate_GivenYearMonthDay_ShouldReturnMatchingPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 1),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17, 501)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByExactDate(2020, 3, 17);

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(1);
		deserialized![0].GetProperty("Path").GetString().Should().Be("1.jpg");
	}

	[Fact]
	public async Task ListPhotosByExactDate_GivenNoMatches_ShouldReturnEmptyArray()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(1999, null, null, 501)).ReturnsAsync([]);

		var result = await Sut.ListPhotosByExactDate(1999);

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().BeEmpty();
	}

	#endregion

	#region ListPhotosByDateRange

	[Fact]
	public async Task ListPhotosByDateRange_GivenStartAndEndDate_ShouldReturnMatchingPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 18), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(
			It.Is<DateTime?>(d => d!.Value.Date == new DateTime(2020, 3, 17)),
			It.Is<DateTime?>(d => d!.Value.Date == new DateTime(2020, 3, 19)), 501))
			.ReturnsAsync(photos);

		var result = await Sut.ListPhotosByDateRange("2020-03-17", "2020-03-19");

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(2);
	}

	[Fact]
	public async Task ListPhotosByDateRange_GivenNoDates_ShouldReturnAllPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), 1),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(null, null, 501)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByDateRange();

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(1);
	}

	[Theory]
	[InlineData("not-a-date", null, "Invalid startDate 'not-a-date'")]
	[InlineData("2020-01-01", "2020-13-45", "Invalid endDate '2020-13-45'")]
	public async Task ListPhotosByDateRange_GivenInvalidDate_ShouldReturnErrorWithoutQuerying(string? startDate, string? endDate, string expectedError)
	{
		var result = await Sut.ListPhotosByDateRange(startDate, endDate);

		result.Should().StartWith(expectedError);
		_dbServiceMock.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task ListPhotosByExactDate_GivenMorePhotosThanTheCap_ShouldListTheFirstOnesAndSayHowManyMatched()
	{
		var photos = Enumerable.Range(1, 501).Select(id => PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), id)).ToList();
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 501)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByExactDate(2020);

		var lines = result.Split('\n', 2);
		lines[0].Should().Be("More than 500 photos matched, listing the first 500. Narrow the query (a shorter date range, an album) to list the others.");
		JsonSerializer.Deserialize<JsonElement[]>(lines[1]).Should().HaveCount(500);
	}

	#endregion

	#region SearchPhotos

	[Theory]
	[InlineData(50, 50)]
	[InlineData(0, 1)]
	[InlineData(-5, 1)]
	[InlineData(100_000, 500)]
	public async Task SearchPhotos_GivenLimit_ShouldPassItClampedToTheDatabase(int limit, int expectedLimit)
	{
		_dbServiceMock.Setup(s => s.SearchPhotos(null, null, "Paris", expectedLimit)).ReturnsAsync([PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), 1)]);

		var result = await Sut.SearchPhotos(location: "Paris", limit: limit);

		JsonSerializer.Deserialize<JsonElement[]>(result).Should().HaveCount(1);
	}

	[Fact]
	public async Task SearchPhotos_GivenInvalidDate_ShouldReturnErrorWithoutQuerying()
	{
		var result = await Sut.SearchPhotos(startDate: "yesterday");

		result.Should().StartWith("Invalid startDate 'yesterday'");
		_dbServiceMock.VerifyNoOtherCalls();
	}

	#endregion

	#region FindNearLocation

	[Theory]
	[InlineData(91, 0, 10, "Invalid latitude")]
	[InlineData(-90.5, 0, 10, "Invalid latitude")]
	[InlineData(double.NaN, 0, 10, "Invalid latitude")]
	[InlineData(0, 180.1, 10, "Invalid longitude")]
	[InlineData(0, double.NaN, 10, "Invalid longitude")]
	[InlineData(0, 0, 0, "Invalid radiusKm")]
	[InlineData(0, 0, -1, "Invalid radiusKm")]
	[InlineData(0, 0, double.NaN, "Invalid radiusKm")]
	public async Task FindNearLocation_GivenInvalidArguments_ShouldReturnErrorWithoutQuerying(double latitude, double longitude, double radiusKm, string expectedError)
	{
		var result = await Sut.FindNearLocation(latitude, longitude, radiusKm);

		result.Should().StartWith(expectedError);
		_dbServiceMock.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task FindNearLocation_GivenHugeRadiusAndLimit_ShouldCapThem()
	{
		_dbServiceMock.Setup(s => s.FindPhotosNearLocation(48.85, 2.35, 20_038, 500)).ReturnsAsync([new PhotoNearLocationResult("1.jpg", null, null, 1.5)]);

		var result = await Sut.FindNearLocation(48.85, 2.35, double.PositiveInfinity, int.MaxValue);

		JsonSerializer.Deserialize<JsonElement[]>(result).Should().HaveCount(1);
	}

	#endregion

	#region ViewPhoto

	[Fact]
	public async Task ViewPhoto_GivenExistingPhoto_ShouldReturnMetadataTextAndImageBlock()
	{
		var photo = PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1);
		_dbServiceMock.Setup(s => s.GetPhotoByPath("1.jpg")).ReturnsAsync(photo);
		_photoImageServiceMock
			.Setup(s => s.LoadAndResize("1.jpg", 1280, It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(PhotoImageResult.Success([1, 2, 3], "image/jpeg"));

		var result = await Sut.ViewPhoto("1.jpg");

		result.Content.Should().HaveCount(2);
		result.Content[0].Should().BeOfType<TextContentBlock>();
		result.Content[1].Should().BeOfType<ImageContentBlock>()
			.Which.MimeType.Should().Be("image/jpeg");
	}

	[Fact]
	public async Task ViewPhoto_GivenMaxDimensionAboveCap_ShouldClampToMax()
	{
		var photo = PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1);
		_dbServiceMock.Setup(s => s.GetPhotoByPath("1.jpg")).ReturnsAsync(photo);
		_photoImageServiceMock
			.Setup(s => s.LoadAndResize("1.jpg", 2048, It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(PhotoImageResult.Success([1], "image/jpeg"));

		await Sut.ViewPhoto("1.jpg", 9999);

		_photoImageServiceMock.Verify(s => s.LoadAndResize("1.jpg", 2048, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ViewPhoto_GivenMissingPhoto_ShouldReturnTextOnly()
	{
		_dbServiceMock.Setup(s => s.GetPhotoByPath("missing.jpg")).ReturnsAsync((PhotoEntity?)null);

		var result = await Sut.ViewPhoto("missing.jpg");

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("No photo found with path: missing.jpg");
	}

	[Fact]
	public async Task ViewPhoto_GivenImageLoadFailure_ShouldReturnErrorTextInsteadOfImage()
	{
		var photo = PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1);
		_dbServiceMock.Setup(s => s.GetPhotoByPath("1.jpg")).ReturnsAsync(photo);
		_photoImageServiceMock
			.Setup(s => s.LoadAndResize("1.jpg", It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(PhotoImageResult.Failure(PhotoImageStatus.UnsupportedFormat, "Unsupported image format (cannot inline): 1.jpg"));

		var result = await Sut.ViewPhoto("1.jpg");

		result.Content.Should().HaveCount(2);
		result.Content.Should().AllBeOfType<TextContentBlock>();
	}

	#endregion

	#region ViewPhotosByExactDate

	[Fact]
	public async Task ViewPhotosByExactDate_GivenMatches_ShouldReturnHeaderListAndImagePerPhoto()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17, 7)).ReturnsAsync(photos);
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByExactDate(2020, 3, 17);

		// header + json list + (path text + image) per photo
		result.Content.Should().HaveCount(2 + 2 * 2);
		result.Content.OfType<ImageContentBlock>().Should().HaveCount(2);
	}

	[Fact]
	public async Task ViewPhotosByExactDate_GivenMoreMatchesThanMaxCount_ShouldCapAndAnnounce()
	{
		var photos = Enumerable.Range(1, 10)
			.Select(i => PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17).AddMinutes(i), i))
			.ToList();
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17, 4)).ReturnsAsync(photos);
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByExactDate(2020, 3, 17, maxCount: 3);

		result.Content.OfType<ImageContentBlock>().Should().HaveCount(3);
		((TextContentBlock)result.Content[0]).Text.Should().Be("More than 3 photos matched, showing the first 3 inline in date order. Narrow the query or raise maxCount (max 20) for more.");
	}

	[Fact]
	public async Task ViewPhotosByExactDate_GivenNoMatches_ShouldReturnTextOnly()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(1999, null, null, 7)).ReturnsAsync([]);

		var result = await Sut.ViewPhotosByExactDate(1999);

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("No photos found to view.");
	}

	#endregion

	#region ViewPhotosByDateRange

	[Fact]
	public async Task ViewPhotosByDateRange_GivenInvalidDate_ShouldReturnErrorText()
	{
		var result = await Sut.ViewPhotosByDateRange(endDate: "31/12/2020");

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().StartWith("Invalid endDate '31/12/2020'");
		_dbServiceMock.VerifyNoOtherCalls();
	}

	#endregion

	#region ViewPhotosByAlbumName

	[Fact]
	public async Task ViewPhotosByAlbumName_GivenExistingAlbum_ShouldReturnImages()
	{
		var photos = new List<PhotoEntity> { PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1) };
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Vacation", 7))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByAlbumName("Vacation");

		result.Content.OfType<ImageContentBlock>().Should().HaveCount(1);
	}

	[Fact]
	public async Task ViewPhotosByAlbumName_GivenMissingAlbum_ShouldReturnNotFoundText()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Ghost", 7))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ViewPhotosByAlbumName("Ghost");

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("Album with name 'Ghost' not found.");
	}

	#endregion

	#region GetPhoto

	[Fact]
	public async Task GetPhoto_GivenExistingPath_ShouldSerializeFullMetadataWithoutNullValues()
	{
		var photo = PhotoEntityFakes.CreateWithExifData(exifData: ExifDataFakes.WithReverseGeocodes(["Italy", "Arezzo"]), sha1Hash: "abc", id: 7)
			with { DateTaken = new DateTime(2008, 10, 22, 16, 28, 39), Latitude = 43.4674, Longitude = 11.8851 };
		_dbServiceMock.Setup(s => s.GetPhotoByPath("7.jpg")).ReturnsAsync(photo);

		var result = await Sut.GetPhoto("7.jpg");

		var json = JsonSerializer.Deserialize<JsonElement>(result);
		using (new AssertionScope())
		{
			json.GetProperty("Id").GetInt64().Should().Be(7);
			json.GetProperty("Path").GetString().Should().Be("7.jpg");
			json.GetProperty("DateTaken").GetDateTime().Should().Be(new DateTime(2008, 10, 22, 16, 28, 39));
			json.GetProperty("Latitude").GetDouble().Should().Be(43.4674);
			json.GetProperty("Longitude").GetDouble().Should().Be(11.8851);
			json.GetProperty("Address1").GetString().Should().Be("Italy");
			json.GetProperty("Address2").GetString().Should().Be("Arezzo");
			json.GetProperty("Sha1Hash").GetString().Should().Be("abc");
			json.TryGetProperty("CreatedAt", out _).Should().BeTrue();
			json.TryGetProperty("Address3", out _).Should().BeFalse("null values are left out");
			json.TryGetProperty("Year", out _).Should().BeFalse("null values are left out");
		}
	}

	[Fact]
	public async Task GetPhoto_GivenMissingPath_ShouldReturnNotFoundText()
	{
		_dbServiceMock.Setup(s => s.GetPhotoByPath("x.jpg")).ReturnsAsync((PhotoEntity?)null);

		var result = await Sut.GetPhoto("x.jpg");

		result.Should().Be("No photo found with path: x.jpg");
	}

	#endregion

	#region ListAlbums

	[Fact]
	public async Task ListAlbums_ShouldSerializeIdNameTypeNameCreatedAtAndConfiguration()
	{
		var album = AlbumEntityFakes.WithReverseGeocodeAndId(3, new AlbumReverseGeocode(Address1: "Italy"));
		_dbServiceMock.Setup(s => s.GetAllAlbums()).ReturnsAsync([album]);

		var result = await Sut.ListAlbums();

		var json = JsonSerializer.Deserialize<JsonElement[]>(result)!.Should().ContainSingle().Subject;
		using (new AssertionScope())
		{
			json.GetProperty("Id").GetInt32().Should().Be(3);
			json.GetProperty("Name").GetString().Should().Be(album.Name);
			json.GetProperty("Type").GetString().Should().Be("ReverseGeocode");
			json.GetProperty("CreatedAt").GetDateTime().Should().Be(album.CreatedAt);
			json.GetProperty("Configuration").GetString().Should().Be(album.Configuration);
		}
	}

	#endregion

	#region GetStatistics

	[Theory]
	[InlineData("week")]
	[InlineData("")]
	public async Task GetStatistics_GivenUnknownGroupBy_ShouldReturnUsageMessageWithoutQueryingTheArchive(string groupBy)
	{
		// The strict mock has no setup: a call to the archive throws.
		var result = await Sut.GetStatistics(groupBy);

		result.Should().Be($"Unknown groupBy value '{groupBy}'. Use: year, month, location, address1, address2, address3, address4");
	}

	[Fact]
	public async Task GetStatistics_GivenJsonNullGroupBy_ShouldReturnUsageMessageWithoutPassingNullToTheArchive()
	{
		// The SDK binds a JSON null to the parameter instead of its default. An IDbService decorator of a host application doesn't expect a null groupBy:
		// the strict mock has no setup, so a call to the archive throws.
		var tool = McpServerTool.Create(typeof(ArchiveQueryMcpTools).GetMethod(nameof(ArchiveQueryMcpTools.GetStatistics))!, _ => Sut);
		var arguments = new Dictionary<string, JsonElement> { ["groupBy"] = JsonDocument.Parse("null").RootElement };
		var request = new RequestContext<CallToolRequestParams>(new Mock<McpServer>().Object, new JsonRpcRequest { Method = RequestMethods.ToolsCall },
			new CallToolRequestParams { Name = "get_statistics", Arguments = arguments });

		var result = await tool.InvokeAsync(request);

		result.IsError.Should().NotBe(true);
		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("Unknown groupBy value ''. Use: year, month, location, address1, address2, address3, address4");
	}

	[Theory]
	[InlineData("year")]
	[InlineData(" Year ")]
	[InlineData("ADDRESS4")]
	public async Task GetStatistics_GivenKnownGroupByOnEmptyArchive_ShouldReturnEmptyJsonArray(string groupBy)
	{
		_dbServiceMock.Setup(s => s.GetPhotoStatistics(groupBy)).ReturnsAsync([]);

		var result = await Sut.GetStatistics(groupBy);

		result.Should().Be("[]");
	}

	[Fact]
	public async Task GetStatistics_GivenRows_ShouldSerializeThemWithoutNullValues()
	{
		_dbServiceMock.Setup(s => s.GetPhotoStatistics("year")).ReturnsAsync([new PhotoStatisticsRow(2008, null, null, 4)]);

		var result = await Sut.GetStatistics();

		result.Should().Be("[{\"Year\":2008,\"Count\":4}]");
	}

	#endregion

	#region ViewPhotosByAlbumId

	[Fact]
	public async Task ViewPhotosByAlbumId_GivenExistingAlbum_ShouldReturnHeaderListAndImagePerPhoto()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 16), 2),
		};
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(4, 7)).ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByAlbumId(4);

		result.Content.Should().HaveCount(2 + 2 * 2);
		((TextContentBlock)result.Content[0]).Text.Should().Be("Showing 2 photo(s) inline in date order.");
		result.Content.OfType<ImageContentBlock>().Should().HaveCount(2);
	}

	[Fact]
	public async Task ViewPhotosByAlbumId_GivenMissingAlbum_ShouldReturnNotFoundText()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(99, 7)).ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ViewPhotosByAlbumId(99);

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("Album with id 99 not found.");
	}

	[Fact]
	public async Task ViewPhotosByAlbumId_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationText()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(5, 7)).ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []));

		var result = await Sut.ViewPhotosByAlbumId(5);

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("Album with id 5 has invalid configuration.");
	}

	#endregion

	#region Bounded reads

	[Fact]
	public async Task ListPhotosByExactDate_GivenNoArguments_ShouldReadAtMostOneMorePhotoThanItLists()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(null, null, null, 501)).ReturnsAsync([]);

		await Sut.ListPhotosByExactDate();

		_dbServiceMock.Verify(s => s.GetPhotosByDate(null, null, null, 501), Times.Once);
	}

	[Theory]
	[InlineData(6, 7)]
	[InlineData(50, 21)]
	[InlineData(0, 2)]
	[InlineData(-3, 2)]
	public async Task ViewPhotosByDateRange_GivenMaxCount_ShouldReadOneMorePhotoThanItInlines(int maxCount, int expectedLimit)
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(null, null, expectedLimit)).ReturnsAsync([]);

		await Sut.ViewPhotosByDateRange(maxCount: maxCount);

		_dbServiceMock.Verify(s => s.GetPhotosByDateRange(null, null, expectedLimit), Times.Once);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ViewPhotosByExactDate_GivenNonPositiveMaxCount_ShouldInlineOnePhoto(int maxCount)
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 18), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 2)).ReturnsAsync(photos);
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByExactDate(2020, maxCount: maxCount);

		result.Content.OfType<ImageContentBlock>().Should().ContainSingle();
		((TextContentBlock)result.Content[0]).Text.Should().StartWith("More than 1 photo matched, showing the first 1 inline");
	}

	#endregion

	#region View arguments

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ViewPhoto_GivenNonPositiveMaxDimension_ShouldUseTheDefault(int maxDimension)
	{
		_dbServiceMock.Setup(s => s.GetPhotoByPath("1.jpg")).ReturnsAsync(PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1));
		SetupImageServiceReturnsJpeg();

		await Sut.ViewPhoto("1.jpg", maxDimension);

		_photoImageServiceMock.Verify(s => s.LoadAndResize("1.jpg", 1280, 80, It.IsAny<CancellationToken>()), Times.Once);
	}

	#endregion
}

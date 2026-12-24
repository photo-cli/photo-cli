using ModelContextProtocol.Protocol;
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
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(1))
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
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(99))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ListPhotosByAlbumId(99);

		result.Should().Be("Album with id 99 not found.");
	}

	[Fact]
	public async Task ListPhotosByAlbumId_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(5))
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
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Vacation"))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));

		var result = await Sut.ListPhotosByAlbumName("Vacation");

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(1);
		deserialized![0].GetProperty("Path").GetString().Should().Be("1.jpg");
	}

	[Fact]
	public async Task ListPhotosByAlbumName_GivenNonExistingAlbumName_ShouldReturnNotFoundMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Ghost"))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ListPhotosByAlbumName("Ghost");

		result.Should().Be("Album with name 'Ghost' not found.");
	}

	[Fact]
	public async Task ListPhotosByAlbumName_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Broken"))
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
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null)).ReturnsAsync(photos);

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
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByExactDate(2020, 3, 17);

		var deserialized = JsonSerializer.Deserialize<JsonElement[]>(result);
		deserialized.Should().HaveCount(1);
		deserialized![0].GetProperty("Path").GetString().Should().Be("1.jpg");
	}

	[Fact]
	public async Task ListPhotosByExactDate_GivenNoMatches_ShouldReturnEmptyArray()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(1999, null, null)).ReturnsAsync([]);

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
			It.Is<DateTime?>(d => d!.Value.Date == new DateTime(2020, 3, 19))))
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
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(null, null)).ReturnsAsync(photos);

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
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null)).ReturnsAsync(photos);

		var result = await Sut.ListPhotosByExactDate(2020);

		var lines = result.Split('\n', 2);
		lines[0].Should().Be("501 photos matched, listing the first 500. Narrow the query (a shorter date range, an album) to list the others.");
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
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17)).ReturnsAsync(photos);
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
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, 3, 17)).ReturnsAsync(photos);
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByExactDate(2020, 3, 17, maxCount: 3);

		result.Content.OfType<ImageContentBlock>().Should().HaveCount(3);
		((TextContentBlock)result.Content[0]).Text.Should().Contain("10 photos matched");
	}

	[Fact]
	public async Task ViewPhotosByExactDate_GivenNoMatches_ShouldReturnTextOnly()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(1999, null, null)).ReturnsAsync([]);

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
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Vacation"))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));
		SetupImageServiceReturnsJpeg();

		var result = await Sut.ViewPhotosByAlbumName("Vacation");

		result.Content.OfType<ImageContentBlock>().Should().HaveCount(1);
	}

	[Fact]
	public async Task ViewPhotosByAlbumName_GivenMissingAlbum_ShouldReturnNotFoundText()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Ghost"))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.ViewPhotosByAlbumName("Ghost");

		result.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
			.Which.Text.Should().Be("Album with name 'Ghost' not found.");
	}

	#endregion
}

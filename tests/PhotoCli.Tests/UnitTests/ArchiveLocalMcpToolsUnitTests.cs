using PhotoCli.Archive.McpTools;

namespace PhotoCli.Tests.UnitTests;

public class ArchiveLocalMcpToolsUnitTests
{
	private static readonly string ArchiveRoot = Path.GetFullPath("/archive");
	private readonly Mock<IDbService> _dbServiceMock = new(MockBehavior.Strict);
	private readonly Mock<IProcessLauncher> _processLauncherMock = new(MockBehavior.Strict);
	private readonly IArchivePathResolver _archivePathResolver = new ArchivePathResolver(new MockFileSystem(), new ArchiveDatabaseOptions(ArchiveRoot));

	private ArchiveLocalMcpTools Sut => new(_dbServiceMock.Object, _processLauncherMock.Object, _archivePathResolver);

	#region OpenPhotosByAlbumId

	[Fact]
	public async Task OpenPhotosByAlbumId_GivenExistingAlbumId_ShouldOpenPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2021, 3, 10), 2),
		};
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(1, 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).Returns(Task.CompletedTask);

		var result = await Sut.OpenPhotosByAlbumId(1);

		result.Should().Be("Opened 2 photo(s) in the default viewer.");
		_processLauncherMock.Verify(s => s.Launch(It.Is<List<string>>(paths =>
			paths.Count == 2 &&
			paths[0] == Path.Combine(ArchiveRoot, "1.jpg") &&
			paths[1] == Path.Combine(ArchiveRoot, "2.jpg"))), Times.Once);
	}

	[Fact]
	public async Task OpenPhotosByAlbumId_GivenNonExistingAlbumId_ShouldReturnNotFoundMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(99, 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.OpenPhotosByAlbumId(99);

		result.Should().Be("Album with id 99 not found.");
	}

	[Fact]
	public async Task OpenPhotosByAlbumId_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosById(5, 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []));

		var result = await Sut.OpenPhotosByAlbumId(5);

		result.Should().Be("Album with id 5 has invalid configuration.");
	}

	#endregion

	#region OpenPhotosByAlbumName

	[Fact]
	public async Task OpenPhotosByAlbumName_GivenExistingAlbumName_ShouldOpenPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1),
		};
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Vacation", 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos));
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).Returns(Task.CompletedTask);

		var result = await Sut.OpenPhotosByAlbumName("Vacation");

		result.Should().Be("Opened 1 photo(s) in the default viewer.");
		_processLauncherMock.Verify(s => s.Launch(It.Is<List<string>>(paths =>
			paths.Count == 1 &&
			paths[0] == Path.Combine(ArchiveRoot, "1.jpg"))), Times.Once);
	}

	[Fact]
	public async Task OpenPhotosByAlbumName_GivenNonExistingAlbumName_ShouldReturnNotFoundMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Ghost", 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []));

		var result = await Sut.OpenPhotosByAlbumName("Ghost");

		result.Should().Be("Album with name 'Ghost' not found.");
	}

	[Fact]
	public async Task OpenPhotosByAlbumName_GivenInvalidConfiguration_ShouldReturnInvalidConfigurationMessage()
	{
		_dbServiceMock.Setup(s => s.GetAlbumPhotosByName("Broken", 201))
			.ReturnsAsync(new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []));

		var result = await Sut.OpenPhotosByAlbumName("Broken");

		result.Should().Be("Album with name 'Broken' has invalid configuration.");
	}

	#endregion

	#region OpenPhotosByExactDate

	[Fact]
	public async Task OpenPhotosByExactDate_GivenYearOnly_ShouldOpenMatchingPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 201)).ReturnsAsync(photos);
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).Returns(Task.CompletedTask);

		var result = await Sut.OpenPhotosByExactDate(2020);

		result.Should().Be("Opened 2 photo(s) in the default viewer.");
	}

	[Fact]
	public async Task OpenPhotosByExactDate_GivenNoMatches_ShouldReturnNoPhotosMessage()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDate(1999, null, null, 201)).ReturnsAsync([]);

		var result = await Sut.OpenPhotosByExactDate(1999);

		result.Should().Be("No photos found to open.");
	}

	#endregion

	#region OpenPhotosByDateRange

	[Fact]
	public async Task OpenPhotosByDateRange_GivenStartAndEndDate_ShouldOpenMatchingPhotos()
	{
		var photos = new List<PhotoEntity>
		{
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 17), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 3, 18), 2),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(
			It.Is<DateTime?>(d => d!.Value.Date == new DateTime(2020, 3, 17)),
			It.Is<DateTime?>(d => d!.Value.Date == new DateTime(2020, 3, 19)), 201))
			.ReturnsAsync(photos);
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).Returns(Task.CompletedTask);

		var result = await Sut.OpenPhotosByDateRange("2020-03-17", "2020-03-19");

		result.Should().Be("Opened 2 photo(s) in the default viewer.");
	}

	[Fact]
	public async Task OpenPhotosByDateRange_GivenNoDates_AndNoPhotos_ShouldReturnNoPhotosMessage()
	{
		_dbServiceMock.Setup(s => s.GetPhotosByDateRange(null, null, 201)).ReturnsAsync([]);

		var result = await Sut.OpenPhotosByDateRange();

		result.Should().Be("No photos found to open.");
	}

	#endregion

	#region Path safety

	[Fact]
	public async Task OpenPhotosByExactDate_GivenPhotoPathOutsideArchive_ShouldNotLaunchIt()
	{
		var photos = new List<PhotoEntity>
		{
			new("../outside.jpg", DateTime.Now, new DateTime(2020, 1, 1)),
			new("/etc/passwd", DateTime.Now, new DateTime(2020, 1, 1)),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 201)).ReturnsAsync(photos);

		var result = await Sut.OpenPhotosByExactDate(2020);

		result.Should().Be("No photo paths are inside the archive folder.");
		_processLauncherMock.Verify(s => s.Launch(It.IsAny<IEnumerable<string>>()), Times.Never);
	}

	[Fact]
	public async Task OpenPhotosByExactDate_GivenMixedPaths_ShouldLaunchOnlyPathsInsideArchive()
	{
		var photos = new List<PhotoEntity>
		{
			new("2020/inside.jpg", DateTime.Now, new DateTime(2020, 1, 1)),
			new("../../outside.jpg", DateTime.Now, new DateTime(2020, 1, 1)),
		};
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 201)).ReturnsAsync(photos);
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).Returns(Task.CompletedTask);

		var result = await Sut.OpenPhotosByExactDate(2020);

		result.Should().Be("Opened 1 photo(s) in the default viewer.");
		_processLauncherMock.Verify(s => s.Launch(It.Is<List<string>>(paths => paths.Count == 1 && paths[0] == Path.Combine(ArchiveRoot, "2020", "inside.jpg"))), Times.Once);
	}

	#endregion

	#region Limits and failures

	[Fact]
	public async Task OpenPhotosByDateRange_GivenInvalidDate_ShouldReturnErrorWithoutQueryingOrOpening()
	{
		var result = await Sut.OpenPhotosByDateRange("2020-01-01", "not-a-date");

		result.Should().Be("Invalid endDate 'not-a-date': use an ISO 8601 date, e.g. 2023-01-31.");
		_dbServiceMock.VerifyNoOtherCalls();
		_processLauncherMock.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task OpenPhotosByExactDate_GivenMorePhotosThanTheCap_ShouldRefuseToOpenThem()
	{
		var photos = Enumerable.Range(1, 201).Select(id => PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), id)).ToList();
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 201)).ReturnsAsync(photos);

		var result = await Sut.OpenPhotosByExactDate(2020);

		result.Should().Be("More than 200 photos matched, open_* opens at most 200 at once. Narrow the query (a shorter date range, an album).");
		_processLauncherMock.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task OpenPhotosByExactDate_GivenLauncherFails_ShouldReturnItsMessage()
	{
		var photos = new List<PhotoEntity> { PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 1, 1), 1) };
		_dbServiceMock.Setup(s => s.GetPhotosByDate(2020, null, null, 201)).ReturnsAsync(photos);
		_processLauncherMock.Setup(s => s.Launch(It.IsAny<List<string>>())).ThrowsAsync(new PhotoCliException("Opening photos in a viewer is only supported on macOS."));

		var result = await Sut.OpenPhotosByExactDate(2020);

		result.Should().Be("Could not open the photos: Opening photos in a viewer is only supported on macOS.");
	}

	#endregion
}

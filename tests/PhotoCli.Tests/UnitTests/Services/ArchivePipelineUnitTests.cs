namespace PhotoCli.Tests.UnitTests.Services;

/// <summary>
/// What <see cref="ArchivePipeline.Run"/> returns to an application, and when it can be cancelled. The order of the steps and the exit code of every result are
/// covered by <see cref="ArchiveRunnerUnitTests"/>, which runs the pipeline as the archive verb does.
/// </summary>
public class ArchivePipelineUnitTests
{
	private const string SourceFolderPath = "source-folder";
	private const string ArchivePath = "output-folder";
	private const string RelativeDirectory = "2020/05/17";

	private readonly List<string> _steps = [];
	private readonly CancellationTokenSource _cancellation = new();
	private readonly Mock<IPhotoCollectorService> _photoCollector = new(MockBehavior.Strict);
	private readonly Mock<IExifDataAppenderService> _exifDataAppender = new(MockBehavior.Strict);
	private readonly Mock<IFileService> _fileService = new(MockBehavior.Strict);
	private readonly Mock<IReverseGeocodeFetcherService> _reverseGeocodeFetcher = new(MockBehavior.Strict);
	private readonly Mock<IDbService> _dbService = new(MockBehavior.Strict);
	private readonly IReadOnlyCollection<Photo> _photos = [PhotoFakes.WithSourcePathAndExifData("photo.jpg", ExifDataFakes.Create(new DateTime(2020, 5, 17), new Coordinate(40.1, 30.2)))];
	private readonly List<PhotoEntity> _archivedPhotos = [PhotoEntityFakes.WithExifData(ExifDataFakes.Valid())];

	/// <summary>Cancels while the named step runs.</summary>
	private string? _cancelDuring;

	private void Step(string name)
	{
		_steps.Add(name);
		if (name == _cancelDuring)
		{
			_cancellation.Cancel();
		}
	}

	private Task<ArchivePipelineResult> Run(ArchiveOptions options, ExifDataResult? exifDataResult = null, bool verified = true, bool addressesFound = true,
		AlbumResult albumResult = AlbumResult.Successful)
	{
		var fileSystem = new MockFileSystem();
		fileSystem.AddDirectory(SourceFolderPath);

		_photoCollector.Setup(s => s.Collect(SourceFolderPath, true, true)).Callback(() => Step("collect")).Returns(_photos);
		_exifDataAppender.Setup(s => s.ExtractExifData(_photos)).Callback(() => Step("exif")).Returns(exifDataResult ?? new ExifDataResult(_photos, true, true, true, null));
		_fileService.Setup(s => s.CalculateFileHash(_photos)).Callback(() => Step("hash")).ReturnsAsync(_photos);
		_reverseGeocodeFetcher.Setup(s => s.RateLimitWarning());
		_reverseGeocodeFetcher.Setup(s => s.Fetch(_photos, false)).Callback(() => Step("address")).ReturnsAsync(new ReverseGeocodeResult(_photos, addressesFound));
		_fileService.Setup(s => s.CopyIfNotExists(_photos, ArchivePath, options.IsDryRun)).Callback(() => Step("copy")).Returns(_photos);
		_fileService.Setup(s => s.VerifyFileIntegrity(_photos)).Callback(() => Step("verify")).ReturnsAsync(verified);
		_fileService.Setup(s => s.DeletePhotoSources(_photos, options.IsDryRun)).Callback(() => Step("delete"));
		_dbService.Setup(s => s.GetAlbumByName(It.IsAny<string>())).ReturnsAsync((AlbumEntity?)null);
		_dbService.Setup(s => s.Archive(_photos, options.IsDryRun)).Callback(() => Step("save")).ReturnsAsync(new ArchiveResult(true, _archivedPhotos));
		_dbService.Setup(s => s.NewIndividualAlbum(It.IsAny<string>(), _archivedPhotos, options.IsDryRun)).Callback(() => Step("album")).ReturnsAsync(albumResult);

		var directoryGrouper = Mock.Of<IDirectoryGrouperService>(s => s.GroupFiles(_photos, SourceFolderPath, FolderProcessType.FlattenAllSubFolders, GroupByFolderType.YearMonthDay,
			true, true, false) == new Dictionary<string, IReadOnlyCollection<Photo>> { { RelativeDirectory, _photos } });
		var duplicatePhotoRemove = Mock.Of<IDuplicatePhotoRemoveService>(s => s.GroupAndFilterByPhotoHash(_photos) == _photos);
		var fileNamer = Mock.Of<IFileNamerService>(s => s.SetArchiveFileName(_photos) == _photos);
		var sut = new ArchivePipeline(NullLogger<ArchivePipeline>.Instance, options, _photoCollector.Object, _exifDataAppender.Object, directoryGrouper, fileNamer, _fileService.Object,
			fileSystem, _reverseGeocodeFetcher.Object, Mock.Of<IConsoleWriter>(), duplicatePhotoRemove, new ArchiveDatabaseOptions(ArchivePath), _dbService.Object);
		return sut.Run(SourceFolderPath, _cancellation.Token);
	}

	[Fact]
	public async Task Run_StoppedByPhotos_ShouldNameThemAndTouchNothing()
	{
		var noDate = PhotoFakes.WithSourcePathAndExifData("no-date.jpg", ExifDataFakes.Create(null, new Coordinate(40.1, 30.2)));
		var options = ArchiveOptionsFakes.WithPreventAction(SourceFolderPath, ArchiveInvalidFormatAction.Continue, ArchiveNoPhotoTakenDateAction.PreventProcess, ArchiveNoCoordinateAction.Continue);

		var result = await Run(options, new ExifDataResult([.. _photos, noDate], true, false, true, null));

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.PhotosWithNoDate);
			result.StoppedByPhotoPaths.Should().Equal(noDate.PhotoFile.SourcePath);
			result.ArchivedPhotos.Should().BeEmpty();
			_steps.Should().Equal("collect", "exif");
		}
	}

	[Fact]
	public async Task Run_WithACopyThatDiffersFromItsSource_ShouldSaveNothing()
	{
		var result = await Run(ArchiveOptionsFakes.WithDeleteSource(ArchivePath, SourceFolderPath), verified: false);

		result.Status.Should().Be(ArchivePipelineStatus.FileVerifyErrors);
		_steps.Should().Equal(["collect", "exif", "hash", "copy", "verify"], "the source of a photo that isn't archived must stay");
	}

	[Theory]
	[InlineData(MissingReverseGeocodeAction.PreventProcess, ArchivePipelineStatus.PhotosWithMissingReverseGeocode)]
	[InlineData(MissingReverseGeocodeAction.Continue, ArchivePipelineStatus.Success)]
	public async Task Run_WithAMissingAddress_ShouldStopBeforeCopyingOnlyWhenAsked(MissingReverseGeocodeAction action, ArchivePipelineStatus expectedStatus)
	{
		var options = new ArchiveOptions(ArchivePath, SourceFolderPath, reverseGeoCodeProvider: ReverseGeocodeProvider.OpenStreetMapFoundation, missingReverseGeocodeAction: action);

		var result = await Run(options, addressesFound: false);

		result.Status.Should().Be(expectedStatus);
		_steps.Contains("copy").Should().Be(expectedStatus == ArchivePipelineStatus.Success);
	}

	/// <summary>The photos are archived then: an application that sends them again would get "already archived".</summary>
	[Theory]
	[InlineData(AlbumResult.AlbumExists, ArchivePipelineStatus.AlbumExists)]
	[InlineData(AlbumResult.DataInconsistency, ArchivePipelineStatus.AlbumNotSaved)]
	public async Task Run_WhoseAlbumCannotBeSaved_ShouldReturnTheArchivedPhotosAndKeepTheSources(AlbumResult albumResult, ArchivePipelineStatus expectedStatus)
	{
		var options = new ArchiveOptions(ArchivePath, SourceFolderPath, albumType: ArchiveAlbumType.Individual, albumNameNew: "Trips", deleteSource: true);

		var result = await Run(options, albumResult: albumResult);

		using (new AssertionScope())
		{
			result.Status.Should().Be(expectedStatus);
			result.IsSuccess.Should().BeFalse();
			result.ArchivedPhotos.Should().Equal(_archivedPhotos);
			_steps.Should().Equal("collect", "exif", "hash", "copy", "verify", "save", "album");
		}
	}

	[Theory]
	[InlineData("collect")]
	[InlineData("exif")]
	[InlineData("hash")]
	[InlineData("address")]
	public async Task Run_CancelledBeforeCopying_ShouldStopAfterTheStepItIsIn(string step)
	{
		_cancelDuring = step;

		var run = () => Run(ArchiveOptionsFakes.WithValidReverseGeocodeService(ArchivePath, SourceFolderPath));

		await run.Should().ThrowAsync<OperationCanceledException>();
		_steps.Last().Should().Be(step);
	}

	/// <summary>Files without a record would stay in the archive folder.</summary>
	[Theory]
	[InlineData("copy")]
	[InlineData("verify")]
	[InlineData("save")]
	public async Task Run_CancelledFromCopyingOn_ShouldFinish(string step)
	{
		_cancelDuring = step;

		var result = await Run(ArchiveOptionsFakes.WithDeleteSource(ArchivePath, SourceFolderPath));

		result.Status.Should().Be(ArchivePipelineStatus.Success);
		_steps.Should().Equal("collect", "exif", "hash", "copy", "verify", "save", "delete");
	}
}

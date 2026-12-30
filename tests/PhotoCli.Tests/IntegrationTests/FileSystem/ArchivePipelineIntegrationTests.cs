using System.Net.Http.Headers;
using Microsoft.Data.Sqlite;

namespace PhotoCli.Tests.IntegrationTests.FileSystem;

/// <summary>
/// The archive pipeline as an application other than the CLI runs it: registered with <see cref="ArchivePipelineServiceCollectionExtensions.AddArchiveWriteServices"/>
/// in a service provider per run, on the real file system and a real archive database.
/// </summary>
public sealed class ArchivePipelineIntegrationTests : IDisposable
{
	private const int PhotosOfSingleFolderArchived = 16;

	private readonly string _archivePath = Path.Combine(Path.GetTempPath(), $"photo-cli-archive-pipeline-{Guid.NewGuid():N}");

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		if (Directory.Exists(_archivePath))
		{
			Directory.Delete(_archivePath, true);
		}
	}

	[Fact]
	public async Task Run_PhotosOfAFolder_ShouldCopyThemByTakenDateAndSaveThemInTheArchiveDatabase()
	{
		var (result, statistics) = await Run(new PipelineOptions());

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.IsSuccess.Should().BeTrue();
			result.ArchivedPhotos.Should().HaveCount(PhotosOfSingleFolderArchived);
			result.StoppedByPhotoPaths.Should().BeEmpty();
			result.ArchivedPhotos.Should().OnlyContain(photo => photo.Id > 0 && File.Exists(Path.Combine(_archivePath, photo.Path)));
			result.ArchivedPhotos.Select(photo => photo.Path.Replace('\\', '/')).Should().Contain($"2005/12/14/2005.12.14_14.39.47-{Sha1HashFakes.ItalyFlorence}.jpg");
			statistics.PhotosCopied.Should().Be(PhotosOfSingleFolderArchived);
			File.Exists(Path.Combine(_archivePath, Constants.ArchiveSQLiteDatabaseFileName)).Should().BeTrue();
		}
	}

	/// <summary>Another calendar or decimal separator: the photos of an archive would be archived a second time under other names.</summary>
	[Theory]
	[InlineData("th-TH")]
	[InlineData("fa-IR")]
	[InlineData("de-DE")]
	public async Task Run_InAnotherCulture_ShouldUseTheNamesOfTheArchiveVerb(string cultureName)
	{
		var (first, _) = await Run(new PipelineOptions());

		using var culture = new CultureScope(cultureName);
		var (second, statistics) = await Run(new PipelineOptions());

		using (new AssertionScope())
		{
			first.ArchivedPhotos.Should().HaveCount(PhotosOfSingleFolderArchived);
			second.Status.Should().Be(ArchivePipelineStatus.Success);
			second.ArchivedPhotos.Should().BeEmpty();
			statistics.PhotosExisted.Should().Be(PhotosOfSingleFolderArchived);
		}
	}

	[Fact]
	public async Task Run_PhotosAlreadyArchived_ShouldArchiveNothingMore()
	{
		await Run(new PipelineOptions());

		var (result, statistics) = await Run(new PipelineOptions());

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.ArchivedPhotos.Should().BeEmpty();
			statistics.PhotosCopied.Should().Be(0);
			statistics.PhotosExisted.Should().Be(PhotosOfSingleFolderArchived);
			(await PhotoCountInDatabase()).Should().Be(PhotosOfSingleFolderArchived);
		}
	}

	[Fact]
	public async Task Run_DryRun_ShouldReportThePhotosWithoutCreatingTheArchive()
	{
		var (result, _) = await Run(new PipelineOptions { IsDryRun = true });

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.ArchivedPhotos.Should().HaveCount(PhotosOfSingleFolderArchived);
			Directory.Exists(_archivePath).Should().BeFalse();
		}
	}

	[Fact]
	public async Task Run_WithANewAlbum_ShouldLinkTheArchivedPhotosToIt()
	{
		const string albumName = "Trips";

		var (result, statistics) = await Run(new PipelineOptions { AlbumType = ArchiveAlbumType.Individual, AlbumNameNew = albumName });

		result.Status.Should().Be(ArchivePipelineStatus.Success);
		statistics.UserDefinedAlbumCreated.Should().Be(1);

		var (secondResult, _) = await Run(new PipelineOptions { AlbumType = ArchiveAlbumType.Individual, AlbumNameNew = albumName });
		secondResult.Status.Should().Be(ArchivePipelineStatus.AlbumNameMustBeUnique);
	}

	[Fact]
	public async Task Run_PhotosWithoutTakenDateWhenTheyPreventTheProcess_ShouldStopBeforeCreatingTheArchive()
	{
		var (result, _) = await Run(new PipelineOptions { NoPhotoTakenDateAction = ArchiveNoPhotoTakenDateAction.PreventProcess });

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.PhotosWithNoDate);
			result.IsSuccess.Should().BeFalse();
			result.StoppedByPhotoPaths.Select(Path.GetFileName).Should().BeEquivalentTo("NoPhotoTakenDate.jpg", "NoGpsCoordinateAndNoPhotoTakenDate.jpg");
			result.ArchivedPhotos.Should().BeEmpty();
			Directory.Exists(_archivePath).Should().BeFalse();
		}
	}

	[Fact]
	public async Task Run_FolderThatDoesNotExist_ShouldStop()
	{
		var (result, _) = await Run(new PipelineOptions(), TestImagesPathHelper.NotExistingFolder());

		result.Status.Should().Be(ArchivePipelineStatus.InputFolderNotExists);
	}

	[Fact]
	public async Task Run_FolderWithoutPhotos_ShouldStop()
	{
		var emptyFolder = Directory.CreateDirectory(Path.Combine(_archivePath, "empty")).FullName;

		var (result, _) = await Run(new PipelineOptions(), emptyFolder);

		result.Status.Should().Be(ArchivePipelineStatus.NoPhotoFound);
	}

	[Fact]
	public async Task Run_Cancelled_ShouldThrowBeforeWritingAnything()
	{
		using var cancellationTokenSource = new CancellationTokenSource();
		await cancellationTokenSource.CancelAsync();

		var run = () => Run(new PipelineOptions(), cancellationToken: cancellationTokenSource.Token);

		await run.Should().ThrowAsync<OperationCanceledException>();
		Directory.Exists(_archivePath).Should().BeFalse();
	}

	[Fact]
	public async Task DisposingTheServiceProvider_ShouldCloseTheArchiveDatabaseContext()
	{
		ArchiveDbContext dbContext;
		await using (var serviceProvider = BuildServiceProvider(new PipelineOptions()))
		{
			dbContext = serviceProvider.GetRequiredService<IArchiveDbContextProvider>().CreateOrGetInstance();
			dbContext.Photos.Should().BeEmpty();
		}

		var useAfterDispose = () => dbContext.Photos.Count();
		useAfterDispose.Should().Throw<ObjectDisposedException>();
	}

	private async Task<(ArchivePipelineResult Result, Statistics Statistics)> Run(PipelineOptions options, string? sourceFolderPath = null, CancellationToken cancellationToken = default)
	{
		await using var serviceProvider = BuildServiceProvider(options);
		var result = await serviceProvider.GetRequiredService<IArchivePipeline>().Run(sourceFolderPath ?? TestImagesPathHelper.SingleFolder(), cancellationToken);
		return (result, serviceProvider.GetRequiredService<Statistics>());
	}

	private ServiceProvider BuildServiceProvider(PipelineOptions options)
	{
		var services = new ServiceCollection();
		services.AddLogging();
		services.AddArchiveWriteServices(new ArchiveDatabaseOptions(_archivePath), options, new ApiKeyStore(), new ProductInfoHeaderValue("photo-cli-tests", "1.0"));
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
	}

	private async Task<int> PhotoCountInDatabase()
	{
		await using var serviceProvider = BuildServiceProvider(new PipelineOptions());
		return serviceProvider.GetRequiredService<IArchiveDbContextProvider>().CreateOrGetInstance().Photos.Count();
	}

	private sealed record PipelineOptions : IArchivePipelineOptions
	{
		public bool IsDryRun { get; init; }
		public ArchiveInvalidFormatAction InvalidFileFormatAction { get; init; }
		public ArchiveNoPhotoTakenDateAction NoPhotoTakenDateAction { get; init; }
		public ArchiveNoCoordinateAction NoCoordinateAction { get; init; }
		public short? ExpectedDayRange { get; init; }
		public ArchiveAlbumType? AlbumType { get; init; }
		public string? AlbumNameNew { get; init; }
		public int? AlbumIdUpdate { get; init; }
		public bool AutoReverseGeocodeAlbum { get; init; }
		public bool DeleteSource { get; init; }
		public MissingReverseGeocodeAction MissingReverseGeocodeAction { get; init; }
		public ReverseGeocodeProvider ReverseGeocodeProvider { get; init; } = ReverseGeocodeProvider.Disabled;
		public string? BigDataCloudApiKey { get; init; }
		public IEnumerable<int> BigDataCloudAdminLevels { get; init; } = [];
		public IEnumerable<string> GoogleMapsAddressTypes { get; init; } = [];
		public string? GoogleMapsApiKey { get; init; }
		public IEnumerable<string> OpenStreetMapProperties { get; init; } = [];
		public string? LocationIqApiKey { get; init; }
		public bool? HasPaidLicense { get; init; }
		public string? Language { get; init; }
	}
}

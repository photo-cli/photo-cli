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
	private readonly string _sourcePath = Path.Combine(Path.GetTempPath(), $"photo-cli-archive-pipeline-source-{Guid.NewGuid():N}");

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		foreach (var path in new[] { _archivePath, _sourcePath }.Where(Directory.Exists))
		{
			Directory.Delete(path, true);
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
	public async Task Run_WithANewDateRangeAlbum_ShouldGiveItThePhotosBetweenTheFirstAndTheLastDate()
	{
		var source = SourceFolder("Italy-Florence.jpg", "Italy-Arezzo-1.jpg", "NoPhotoTakenDate.jpg");

		var (result, _) = await Run(new PipelineOptions { AlbumType = ArchiveAlbumType.DateRange, AlbumNameNew = "Italy" }, source);

		result.Status.Should().Be(ArchivePipelineStatus.Success);
		// The photo without a date is in no range: the album holds it by its id.
		(await PhotoPathsOfAlbum("Italy")).Should().BeEquivalentTo(result.ArchivedPhotos.Select(photo => photo.Path)).And.HaveCount(3);
	}

	[Fact]
	public async Task Run_WithADateRangeAlbumOfPhotosWithoutADate_ShouldStop()
	{
		var (result, _) = await Run(new PipelineOptions { AlbumType = ArchiveAlbumType.DateRange, AlbumNameNew = "Italy" }, SourceFolder("NoPhotoTakenDate.jpg"));

		result.Status.Should().Be(ArchivePipelineStatus.NoDateRangeFoundOnPhotos);
	}

	[Theory]
	[InlineData(ArchiveAlbumType.Individual)]
	[InlineData(ArchiveAlbumType.DateRange)]
	public async Task Run_WithAnExistingAlbum_ShouldAddTheNewPhotosToIt(ArchiveAlbumType albumType)
	{
		await Run(new PipelineOptions { AlbumType = albumType, AlbumNameNew = "Trips" }, SourceFolder("Italy-Florence.jpg"));
		var albumId = (await Album("Trips"))!.Id;

		var (result, statistics) = await Run(new PipelineOptions { AlbumType = albumType, AlbumIdUpdate = albumId }, SourceFolder("Kenya.jpg"));

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.ArchivedPhotos.Should().ContainSingle();
			statistics.UserDefinedAlbumUpdated.Should().Be(1);
			(await PhotoPathsOfAlbum("Trips")).Should().HaveCount(2).And.Contain(result.ArchivedPhotos.Single().Path);
		}
	}

	[Fact]
	public async Task Run_WithAnAlbumThatDoesNotExist_ShouldStopBeforeCopying()
	{
		var (result, statistics) = await Run(new PipelineOptions { AlbumType = ArchiveAlbumType.Individual, AlbumIdUpdate = 42 });

		result.Status.Should().Be(ArchivePipelineStatus.AlbumNotFound);
		statistics.PhotosCopied.Should().Be(0);
	}

	/// <summary>The address comes from the cache of the archive database, as on a second run: no request is sent.</summary>
	[Fact]
	public async Task Run_WithAddressAlbums_ShouldSaveTheAddressAndAnAlbumOfEveryLevel()
	{
		var options = new PipelineOptions
		{
			ReverseGeocodeProvider = ReverseGeocodeProvider.OpenStreetMapFoundation,
			OpenStreetMapProperties = [nameof(OpenStreetMapAddress.Country), nameof(OpenStreetMapAddress.City)],
			AutoReverseGeocodeAlbum = true,
		};
		await using (var serviceProvider = BuildServiceProvider(options))
		{
			await serviceProvider.GetRequiredService<IReverseGeocodeCache<OpenStreetMapResponse>>().SetResponse(new ReverseGeocodeRequest(ExifDataFakes.ItalyFlorence().Coordinate!),
				ReverseGeocodeProvider.OpenStreetMapFoundation, new OpenStreetMapResponse { Address = new OpenStreetMapAddress { Country = "Italia", City = "Firenze" } });
		}

		var (result, statistics) = await Run(options, SourceFolder("Italy-Florence.jpg"));

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			var photo = result.ArchivedPhotos.Should().ContainSingle().Subject;
			photo.ReverseGeocodeFormatted.Should().Be("Italia-Firenze");
			(photo.Address1, photo.Address2).Should().Be(("Italia", "Firenze"));
			statistics.ReserveGeocodeRequestSent.Should().Be(0);
			statistics.AutoAddressAlbumCreated.Should().Be(3);
			foreach (var albumName in new[] { "Italia-Firenze", "Italia", "Firenze" })
			{
				(await PhotoPathsOfAlbum(albumName)).Should().Equal([photo.Path], albumName);
			}
		}
	}

	[Fact]
	public async Task Run_WithDeleteSource_ShouldDeleteOnlyTheSourcesItArchived()
	{
		await Run(new PipelineOptions(), SourceFolder("Kenya.jpg"));
		var source = SourceFolder("Kenya.jpg", "Italy-Florence.jpg");
		await File.WriteAllTextAsync(Path.Combine(source, "Italy-Florence.mov"), "video");
		await File.WriteAllTextAsync(Path.Combine(source, "notes.txt"), "not a photo");

		var (result, statistics) = await Run(new PipelineOptions { DeleteSource = true }, source);

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			statistics.SourcePhotoFileDeleted.Should().Be(1);
			statistics.SourceCompanionFileDeleted.Should().Be(1);
			Directory.GetFiles(source).Select(Path.GetFileName).Should().BeEquivalentTo("Kenya.jpg", "notes.txt");
			File.Exists(Path.Combine(_archivePath, Path.ChangeExtension(result.ArchivedPhotos.Single().Path, "mov"))).Should().BeTrue();
		}
	}

	/// <summary>Without their records the archived files are archived once more, and are the source at the same time: deleting it would delete the only copy.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Run_WithDeleteSourceAndTheArchiveAsTheSourceFolder_ShouldKeepTheArchivedFiles(bool sourceIsALink)
	{
		// Creating a symbolic link takes special rights on Windows.
		if (sourceIsALink && OperatingSystem.IsWindows())
		{
			return;
		}
		var (first, _) = await Run(new PipelineOptions(), SourceFolder("Italy-Florence.jpg", "Kenya.jpg"));
		SqliteConnection.ClearAllPools();
		File.Delete(Path.Combine(_archivePath, Constants.ArchiveSQLiteDatabaseFileName));

		var source = sourceIsALink ? Directory.CreateSymbolicLink(Path.Combine(_sourcePath, "link"), _archivePath).FullName : _archivePath;

		var (result, statistics) = await Run(new PipelineOptions { DeleteSource = true }, source);

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.ArchivedPhotos.Should().HaveCount(2);
			statistics.SourcePhotoFileDeleted.Should().Be(0);
			first.ArchivedPhotos.Should().OnlyContain(photo => File.Exists(Path.Combine(_archivePath, photo.Path)));
			Directory.GetFiles(_archivePath, ".photo-cli-*", SearchOption.AllDirectories).Should().BeEmpty();
		}
	}

	/// <summary>
	/// The part of a photo that a killed run or a full disk left. It is never written to or deleted: while this run does, another one could finish it and delete its
	/// source, or have it as a source itself.
	/// </summary>
	[Fact]
	public async Task Run_WithAPartOfAPhotoInTheArchiveFolder_ShouldFailTheVerificationAndChangeNothing()
	{
		var source = SourceFolder("Italy-Florence.jpg");
		var (first, _) = await Run(new PipelineOptions(), source);
		var archivedPhotoPath = Path.Combine(_archivePath, first.ArchivedPhotos.Single().Path);
		var part = (await File.ReadAllBytesAsync(archivedPhotoPath))[..1000];
		await File.WriteAllBytesAsync(archivedPhotoPath, part);

		var (result, _) = await Run(new PipelineOptions { DeleteSource = true }, source);

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.FileVerifyErrors);
			(await File.ReadAllBytesAsync(archivedPhotoPath)).Should().Equal(part);
			Directory.GetFiles(source).Should().ContainSingle();
		}
	}

	/// <summary>The run after one that stopped between copying the photos and deleting their sources finishes what that one began.</summary>
	[Fact]
	public async Task Run_WithDeleteSourceAndFilesInTheArchiveFolderWithoutARecord_ShouldDeleteTheirSources()
	{
		var source = SourceFolder("Italy-Florence.jpg", "Kenya.jpg");
		var (first, _) = await Run(new PipelineOptions(), source);
		SqliteConnection.ClearAllPools();
		File.Delete(Path.Combine(_archivePath, Constants.ArchiveSQLiteDatabaseFileName));

		var (result, statistics) = await Run(new PipelineOptions { DeleteSource = true }, source);

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			statistics.SourcePhotoFileDeleted.Should().Be(2);
			Directory.Exists(source).Should().BeFalse();
			first.ArchivedPhotos.Should().OnlyContain(photo => File.Exists(Path.Combine(_archivePath, photo.Path)));
			Directory.GetFiles(_archivePath, ".photo-cli-*", SearchOption.AllDirectories).Should().BeEmpty();
		}
	}

	/// <summary>A run that stopped between copying the files and saving them left them there.</summary>
	[Fact]
	public async Task Run_WithFilesInTheArchiveFolderWithoutARecord_ShouldArchiveThem()
	{
		var source = SourceFolder("Italy-Florence.jpg", "Kenya.jpg");
		await Run(new PipelineOptions(), source);
		SqliteConnection.ClearAllPools();
		File.Delete(Path.Combine(_archivePath, Constants.ArchiveSQLiteDatabaseFileName));

		var (result, statistics) = await Run(new PipelineOptions(), source);

		using (new AssertionScope())
		{
			result.Status.Should().Be(ArchivePipelineStatus.Success);
			result.ArchivedPhotos.Should().HaveCount(2);
			statistics.PhotosCopied.Should().Be(0);
			(await PhotoCountInDatabase()).Should().Be(2);
		}
	}

	/// <summary>A file lost from the archive folder is copied again, and stays the one photo of the archive and its albums.</summary>
	[Theory]
	[InlineData(ArchiveAlbumType.Individual)]
	[InlineData(ArchiveAlbumType.DateRange)]
	public async Task Run_WithAPhotoWhoseFileIsMissingInTheArchiveFolder_ShouldCopyItWithoutASecondRecord(ArchiveAlbumType albumType)
	{
		var source = SourceFolder("Italy-Florence.jpg", "NoGpsCoordinate.jpg", "NoPhotoTakenDate.jpg");
		var (first, _) = await Run(new PipelineOptions { AlbumType = albumType, AlbumNameNew = "Trips" }, source);
		var albumId = (await Album("Trips"))!.Id;
		foreach (var photo in first.ArchivedPhotos)
		{
			File.Delete(Path.Combine(_archivePath, photo.Path));
		}

		var (second, statistics) = await Run(new PipelineOptions { AlbumType = albumType, AlbumIdUpdate = albumId }, source);

		using (new AssertionScope())
		{
			second.Status.Should().Be(ArchivePipelineStatus.Success);
			second.ArchivedPhotos.Select(photo => photo.Id).Should().BeEquivalentTo(first.ArchivedPhotos.Select(photo => photo.Id));
			second.ArchivedPhotos.Should().OnlyContain(photo => File.Exists(Path.Combine(_archivePath, photo.Path)));
			statistics.PhotosCopied.Should().Be(first.ArchivedPhotos.Count);
			(await PhotoCountInDatabase()).Should().Be(first.ArchivedPhotos.Count);
			(await PhotoPathsOfAlbum("Trips")).Should().HaveCount(first.ArchivedPhotos.Count);
			JsonSerializer.Deserialize<AlbumConfiguration>((await Album("Trips"))!.Configuration)!.PhotoIds.Should().OnlyHaveUniqueItems();
		}
	}

	/// <summary>The video of a photo that was archived without it: sent later, or not copied yet when the run before stopped.</summary>
	[Fact]
	public async Task Run_WithACompanionOfAnArchivedPhoto_ShouldCopyItNextToThePhoto()
	{
		var source = SourceFolder("Italy-Florence.jpg");
		var (first, _) = await Run(new PipelineOptions(), source);
		await File.WriteAllTextAsync(Path.Combine(source, "Italy-Florence.mov"), "video");

		var (second, statistics) = await Run(new PipelineOptions(), source);

		using (new AssertionScope())
		{
			second.Status.Should().Be(ArchivePipelineStatus.Success);
			second.ArchivedPhotos.Should().BeEmpty();
			statistics.PhotosExisted.Should().Be(1);
			statistics.CompanionFilesCopied.Should().Be(1);
			var companionPath = Path.Combine(_archivePath, Path.ChangeExtension(first.ArchivedPhotos.Single().Path, "mov"));
			File.Exists(companionPath).Should().BeTrue();
			(await PhotoCountInDatabase()).Should().Be(1);
		}
	}

	[Fact]
	public async Task Run_WithAFileThatIsNotAPhoto_ShouldArchiveItUnlessItPreventsTheProcess()
	{
		var source = SourceFolder("Italy-Florence.jpg");
		await File.WriteAllTextAsync(Path.Combine(source, "broken.jpg"), "not a photo");

		var (prevented, _) = await Run(new PipelineOptions { InvalidFileFormatAction = ArchiveInvalidFormatAction.PreventProcess }, source);
		var (continued, _) = await Run(new PipelineOptions(), source);

		using (new AssertionScope())
		{
			prevented.Status.Should().Be(ArchivePipelineStatus.PhotosWithInvalidFileFormat);
			prevented.StoppedByPhotoPaths.Select(Path.GetFileName).Should().Equal("broken.jpg");
			continued.Status.Should().Be(ArchivePipelineStatus.Success);
			continued.ArchivedPhotos.Should().HaveCount(2);
		}
	}

	[Fact]
	public async Task Run_WithAPhotoWithoutACoordinateWhenItPreventsTheProcess_ShouldStop()
	{
		var (result, _) = await Run(new PipelineOptions { NoCoordinateAction = ArchiveNoCoordinateAction.PreventProcess }, SourceFolder("Italy-Florence.jpg", "NoGpsCoordinate.jpg"));

		result.Status.Should().Be(ArchivePipelineStatus.PhotosWithNoCoordinate);
		result.StoppedByPhotoPaths.Select(Path.GetFileName).Should().Equal("NoGpsCoordinate.jpg");
	}

	[Fact]
	public async Task Run_WithPhotosOfMoreDaysThanExpected_ShouldStop()
	{
		var (result, _) = await Run(new PipelineOptions { ExpectedDayRange = 30 }, SourceFolder("Italy-Florence.jpg", "Kenya.jpg"));

		result.Status.Should().Be(ArchivePipelineStatus.PhotosWithUnexpectedDateRange);
		result.StoppedByPhotoPaths.Should().BeEmpty();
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

	/// <summary>A new source folder with these photos of the test images.</summary>
	private string SourceFolder(params string[] fileNames)
	{
		var folder = Directory.CreateDirectory(Path.Combine(_sourcePath, Guid.NewGuid().ToString("N"))).FullName;
		foreach (var fileName in fileNames)
		{
			File.Copy(TestImagesPathHelper.SingleFolder(fileName), Path.Combine(folder, fileName));
		}
		return folder;
	}

	private async Task<AlbumEntity?> Album(string name)
	{
		await using var serviceProvider = BuildServiceProvider(new PipelineOptions());
		return await serviceProvider.GetRequiredService<IDbService>().GetAlbumByName(name);
	}

	private async Task<IReadOnlyList<string>> PhotoPathsOfAlbum(string name)
	{
		await using var serviceProvider = BuildServiceProvider(new PipelineOptions());
		var album = await serviceProvider.GetRequiredService<IDbService>().GetAlbumPhotosByName(name);
		return album.Photos!.Select(photo => photo.Path).ToList();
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

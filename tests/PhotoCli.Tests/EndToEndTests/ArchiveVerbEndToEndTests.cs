using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Tests.EndToEndTests;

public class ArchiveVerbEndToEndTests : BaseEndToEndTests
{
	#region Without Reverse Geocode

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics> SingleFolderWithoutReverseGeocoding = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder()),
			[
				Kenya(),
				ItalyFlorence(),
				ItalyArezzo1(),
				ItalyArezzo2(),
				ItalyArezzo3(),
				ItalyArezzo4(),
				ItalyArezzo5(),
				ItalyArezzo6(),
				ItalyArezzo7(),
				ItalyArezzo8(),
				ItalyArezzo9(),
				UnitedKingdom(),
				Spain1(),
				Spain2(),
				NoPhotoTakenDate(),
				NoGpsCoordinate()
			],
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics> SubFoldersWithoutReverseGeocoding = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SubFolders()),
			[
				Kenya(),
				ItalyFlorence(),
				ItalyArezzo1(),
				ItalyArezzo2(),
				ItalyArezzo3(),
				ItalyArezzo4(),
				ItalyArezzo5(),
				ItalyArezzo6(),
				ItalyArezzo7(),
				ItalyArezzo8(),
				ItalyArezzo9(),
				UnitedKingdom(),
				Spain1(),
				Spain2(),
				NoPhotoTakenDate(),
				NoGpsCoordinate()
			],
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	[Theory]
	[MemberData(nameof(SingleFolderWithoutReverseGeocoding))]
	[MemberData(nameof(SubFoldersWithoutReverseGeocoding))]
	public async Task Run_WithoutReverseGeocodeGivingArguments_ShouldCreateAndVerifyPhotosOnFileSystem(ICollection<string> args, List<PhotoEntity> expectedPhotoEntities, Statistics expectedStatistics)
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();
		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		var actualStatistics = await RunMainOutputAsStatistics(args);
		var actualPhotoEntities = await ReadPhotoEntitiesFromSqLite(outputFolder);
		using (new AssertionScope())
		{
			actualPhotoEntities.Should().BeEquivalentTo(expectedPhotoEntities, c => c
				.Excluding(e => e.Id)
				.Excluding(e => e.CreatedAt));

			actualStatistics.Should().BeEquivalentTo(expectedStatistics);
		}
		DeleteOutput(outputFolder);
	}

	#endregion

	#region With ReverseGeocode

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics> SingleFolderWithReverseGeocoding = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(),
				reverseGeocodeProvider: ReverseGeocodeProvider.BigDataCloud, bigDataCloudAdminLevels: ["3", "4", "5", "6", "7"]),
			[
				Kenya(),
				ItalyFlorence(),
				ItalyArezzo1(),
				ItalyArezzo2(),
				ItalyArezzo3(),
				ItalyArezzo4(),
				ItalyArezzo5(),
				ItalyArezzo6(),
				ItalyArezzo7(),
				ItalyArezzo8(),
				ItalyArezzo9(),
				UnitedKingdom(),
				Spain1(),
				Spain2(),
				NoPhotoTakenDate(),
				NoGpsCoordinate()
			],
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics> SubFoldersWithReverseGeocoding = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SubFolders(),
				reverseGeocodeProvider: ReverseGeocodeProvider.BigDataCloud, bigDataCloudAdminLevels: ["3", "4", "5", "6", "7"]),
			[
				Kenya(),
				ItalyFlorence(),
				ItalyArezzo1(),
				ItalyArezzo2(),
				ItalyArezzo3(),
				ItalyArezzo4(),
				ItalyArezzo5(),
				ItalyArezzo6(),
				ItalyArezzo7(),
				ItalyArezzo8(),
				ItalyArezzo9(),
				UnitedKingdom(),
				Spain1(),
				Spain2(),
				NoPhotoTakenDate(),
				NoGpsCoordinate()
			],
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	[Trait(TestCategories.Category, TestCategories.LiveApi)]
	[Theory]
	[MemberData(nameof(SingleFolderWithReverseGeocoding))]
	[MemberData(nameof(SubFoldersWithReverseGeocoding))]
	public async Task Run_WithReverseGeocodeGivingArguments_ShouldCreateAndVerifyPhotosOnFileSystem(ICollection<string> args, List<PhotoEntity> expectedPhotoEntities, Statistics expectedStatistics)
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();

		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		var actualStatistics = await RunMainOutputAsStatistics(args);
		var actualPhotoEntities = await ReadPhotoEntitiesFromSqLite(outputFolder);

		using (new AssertionScope())
		{
			actualPhotoEntities.Should().BeEquivalentTo(expectedPhotoEntities, c => c
				.Excluding(e => e.Id).Excluding(e => e.CreatedAt).Excluding(e => e.ReverseGeocodeFormatted)
				.Excluding(e => e.Address1).Excluding(e => e.Address2).Excluding(e => e.Address3).Excluding(e => e.Address4)
				.Excluding(e => e.Address5).Excluding(e => e.Address6).Excluding(e => e.Address7).Excluding(e => e.Address8));

			foreach (var actualPhotoEntity in actualPhotoEntities)
			{
				if (actualPhotoEntity is { Latitude: not null, Longitude: not null })
				{
					actualPhotoEntity.ReverseGeocodeFormatted.Should().NotBeNullOrEmpty();
					actualPhotoEntity.Address1.Should().NotBeNullOrEmpty();
				}
				else
				{
					actualPhotoEntity.ReverseGeocodeFormatted.Should().BeNullOrEmpty();
					actualPhotoEntity.Address1.Should().BeNullOrEmpty();
				}
			}
			actualStatistics.Should().BeEquivalentTo(expectedStatistics, c => c
				.Excluding(e => e.ReserveGeocodeFromMemory)
				.Excluding(e => e.ReserveGeocodeRequestSent)
			);
		}

		DeleteOutput(outputFolder);
	}

	#endregion

	#region No Photo Taken Date Actions & No Coordinate Action

	public static TheoryData<ICollection<string>, ExitCode, ConsoleOutputValues> NoPhotoTakenDateActionWithPreventProcessOption = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(), noPhotoTakenDateAction: ArchiveNoPhotoTakenDateAction.PreventProcess),
			ExitCode.PhotosWithNoDatePreventedProcess,
			new ConsoleOutputValues(18)
		}
	};

	public static TheoryData<ICollection<string>, ExitCode, ConsoleOutputValues> NoCoordinateActionWithPreventProcessOption = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(), noCoordinateAction: ArchiveNoCoordinateAction.PreventProcess),
			ExitCode.PhotosWithNoCoordinatePreventedProcess,
			new ConsoleOutputValues(18)
		}
	};

	public static TheoryData<ICollection<string>, ExitCode, ConsoleOutputValues> NoPhotoTakenDateAndNoCoordinateActionWithPreventProcessOption = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(),
				noPhotoTakenDateAction: ArchiveNoPhotoTakenDateAction.PreventProcess, noCoordinateAction: ArchiveNoCoordinateAction.PreventProcess),
			ExitCode.PhotosWithNoCoordinateAndNoDatePreventedProcess,
			new ConsoleOutputValues(18)
		}
	};

	[Theory]
	[MemberData(nameof(NoPhotoTakenDateActionWithPreventProcessOption))]
	[MemberData(nameof(NoCoordinateActionWithPreventProcessOption))]
	[MemberData(nameof(NoPhotoTakenDateAndNoCoordinateActionWithPreventProcessOption))]
	public async Task Run_NoExifDataPreventActionsWithPreventOptions_ShouldExitWithSpecificExitCodeWithoutCreatingOutputFolder(ICollection<string> args, ExitCode expectedExitCode,
		ConsoleOutputValues expectedConsoleOutput)
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();
		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		var actualOutput = await RunMainRaw(args, expectedExitCode);
		var actualConsoleOutput = ParseConsoleOutput(actualOutput);
		var outputFolderDryRunIsExist = Directory.Exists(outputFolder);
		using (new AssertionScope())
		{
			actualConsoleOutput.Should().Be(expectedConsoleOutput);
			outputFolderDryRunIsExist.Should().Be(false);
		}
		DeleteOutput(outputFolder);
	}

	#endregion

	#region Dry Run

	public static TheoryData<ICollection<string>, Statistics> DryRunSingleFolder = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(), true),
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	public static TheoryData<ICollection<string>, Statistics> DryRunSubFolders = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SubFolders(), true),
			StatisticsFakes.Basic(18, 16, 2, 15, 1, 2, 7)
		}
	};

	[Theory]
	[MemberData(nameof(DryRunSingleFolder))]
	[MemberData(nameof(DryRunSubFolders))]
	public async Task Run_DryRun_ShouldCreateAndVerifyPhotosOnFileSystem(ICollection<string> args, Statistics expectedStatistics)
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();
		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		var actualConsoleOutput = await RunMainOutputAsStatistics(args);
		var outputFolderDryRunIsExist = Directory.Exists(outputFolder);
		using (new AssertionScope())
		{
			actualConsoleOutput.Should().BeEquivalentTo(expectedStatistics);
			outputFolderDryRunIsExist.Should().Be(false);
		}
	}

	[Fact]
	public async Task Run_DryRunWithNewIndividualAlbum_ShouldSucceed()
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();
		var args = CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolder(), true);
		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		args.Add("-y");
		args.Add(nameof(ArchiveAlbumType.Individual));
		args.Add("-a");
		args.Add("dry run album");

		await RunMainRaw(args);

		DeleteOutput(outputFolder);
	}

	#endregion

	#region Companions

	private static readonly List<string> ExpectedCompanionsFilesOnOutput =
	[
		"2023/10/01/2023.10.01_19.00.06-c75e7744129e419c5460aaf92fc85f3c71106439.aae",
		"2023/10/01/2023.10.01_19.00.06-c75e7744129e419c5460aaf92fc85f3c71106439.mov",
		"2023/10/01/2023.10.01_19.00.06-c75e7744129e419c5460aaf92fc85f3c71106439.xmp",

		"2023/10/28/2023.10.28_17.05.59-874c35f5766856b778244c2ee20e79c978e61c5d.aae",
		"2023/10/28/2023.10.28_17.05.59-874c35f5766856b778244c2ee20e79c978e61c5d.mov",
		"2023/10/28/2023.10.28_17.05.59-874c35f5766856b778244c2ee20e79c978e61c5d.xmp",

		"2023/11/11/2023.11.11_13.58.22-c51f74466414a19034a201236e0b020cbeaace6e.aae",
		"2023/11/11/2023.11.11_13.58.22-c51f74466414a19034a201236e0b020cbeaace6e.mov",
		"2023/11/11/2023.11.11_13.58.22-c51f74466414a19034a201236e0b020cbeaace6e.xmp",

		"2024/03/02/2024.03.02_10.50.27-1a48d579acb2b69de659aeed7a26e84035c05791.aae",
		"2024/03/02/2024.03.02_10.50.27-1a48d579acb2b69de659aeed7a26e84035c05791.mov",
		"2024/03/02/2024.03.02_10.50.27-1a48d579acb2b69de659aeed7a26e84035c05791.xmp",

		"2024/05/29/2024.05.29_06.01.21-191fe7ce27dd587b9ee867b6dabaa39785cae5a7.aae",
		"2024/05/29/2024.05.29_06.01.21-191fe7ce27dd587b9ee867b6dabaa39785cae5a7.mov",
		"2024/05/29/2024.05.29_06.01.21-191fe7ce27dd587b9ee867b6dabaa39785cae5a7.xmp",
	];

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics, List<string>> SingleFolderWithoutReverseGeocodingCompanions = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SingleFolderCompanions()),
			[
				Amsterdam(),
				Chios(),
				Copenhagen(),
				Hallstatt(),
				Leiden(),
			],
			StatisticsFakes.Companions(5, 5, 0,5, 0, 0, 5, 15, 15),
			ExpectedCompanionsFilesOnOutput
		}
	};

	public static TheoryData<ICollection<string>, List<PhotoEntity>, Statistics, List<string>> SubFoldersWithoutReverseGeocodingCompanions = new()
	{
		{
			CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(TestImagesPathHelper.SubFoldersCompanions()),
			[
				Amsterdam(),
				Chios(),
				Copenhagen(),
				Hallstatt(),
				Leiden(),
			],
			StatisticsFakes.Companions(5, 5, 0,5, 0, 0, 5, 15, 15),
			ExpectedCompanionsFilesOnOutput
		}
	};

	[Theory]
	[MemberData(nameof(SingleFolderWithoutReverseGeocodingCompanions))]
	[MemberData(nameof(SubFoldersWithoutReverseGeocodingCompanions))]
	public async Task Run_GivingArgumentsWithCompanions_ShouldCreateAndVerifyPhotosOnFileSystem(ICollection<string> args, List<PhotoEntity> expectedPhotoEntities,
		Statistics expectedStatistics, List<string> expectedCompanionFiles)
	{
		var outputFolder = OutputFolderForE2ETestPrivateToEachTest();
		CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);
		var actualStatistics = await RunMainOutputAsStatistics(args);
		var actualPhotoEntities = await ReadPhotoEntitiesFromSqLite(outputFolder);
		using (new AssertionScope())
		{
			actualPhotoEntities.Should().BeEquivalentTo(expectedPhotoEntities, c => c
				.Excluding(e => e.Id)
				.Excluding(e => e.CreatedAt));

			actualStatistics.Should().BeEquivalentTo(expectedStatistics);
			VerifyExpectedFilesOnOutput(expectedCompanionFiles, outputFolder);
		}
		DeleteOutput(outputFolder);
	}

	#endregion

	#region Photos and settings of their own

	[Fact]
	public async Task Run_PhotoWithItsExifDataTwice_ShouldArchiveItByItsTakenDate()
	{
		var photo = await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath);

		var photoEntity = await ArchiveSinglePhoto("twice.jpg", JpegExif.WithSecondBlock(photo, photo));

		photoEntity.DateTaken.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate);
		photoEntity.Path.Should().StartWith(Path.Combine("2023", "06", "01", "2023.06.01_20.13.20-"));
	}

	/// <summary>The extension Canon and Sony cameras give their HEIF photos.</summary>
	[Theory]
	[InlineData("camera.hif")]
	[InlineData("CAMERA.HIF")]
	public async Task Run_HifPhoto_ShouldArchiveIt(string fileName)
	{
		var photoEntity = await ArchiveSinglePhoto(fileName, await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath));

		photoEntity.DateTaken.Should().Be(TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.PhotoTakenDate);
		photoEntity.Path.Should().EndWithEquivalentOf(".hif");
	}

	[Fact]
	public async Task Run_WithAHashSeparatorSavedAsSetting_ShouldUseItInTheFileName()
	{
		var settingsFilePath = UserSettingsIsolation.UserSettingsFilePath;
		try
		{
			await RunMainRaw(["settings", "--key", nameof(ToolOptionsRaw.ArchivePhotoTakenDateHashSeparator), "--value", "_sha1_"]);
			File.Exists(settingsFilePath).Should().BeTrue();

			var photoEntity = await ArchiveSinglePhoto("photo.jpg", await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath));

			Path.GetFileName(photoEntity.Path).Should().Be($"2023.06.01_20.13.20_sha1_{photoEntity.Sha1Hash}.jpg");
		}
		finally
		{
			File.Delete(settingsFilePath);
		}
	}

	/// <summary>Archives a folder with this photo, and checks that its file is where the record says.</summary>
	private async Task<PhotoEntity> ArchiveSinglePhoto(string fileName, byte[] content)
	{
		var root = OutputFolderForE2ETestPrivateToEachTest();
		var (inputFolder, outputFolder) = (Path.Combine(root, "input"), Path.Combine(root, "archive"));
		try
		{
			Directory.CreateDirectory(inputFolder);
			await File.WriteAllBytesAsync(Path.Combine(inputFolder, fileName), content);
			var args = CommandLineArgumentsFakes.ArchiveBuildCommandLineOptionsWithoutOutputPath(inputFolder);
			CommandLineArgumentsFakes.AddOutputPathOptions(outputFolder, args);

			await RunMainRaw(args);

			var photoEntity = (await ReadPhotoEntitiesFromSqLite(outputFolder)).Should().ContainSingle().Subject;
			VerifyExpectedFilesOnOutput([photoEntity.Path], outputFolder);
			return photoEntity;
		}
		finally
		{
			DeleteOutput(root);
		}
	}

	#endregion

	private static async Task<List<PhotoEntity>> ReadPhotoEntitiesFromSqLite(string outputPath)
	{
		var optionsBuilder = new DbContextOptionsBuilder<ArchiveDbContext>();
		var sqliteFilePath = Path.Combine(outputPath, Constants.ArchiveSQLiteDatabaseFileName);
		optionsBuilder.UseSqlite($"Filename={sqliteFilePath}");
		List<PhotoEntity> photoEntities;
		await using (var dbContext = new ArchiveDbContext(optionsBuilder.Options))
		{
			photoEntities = await dbContext.Photos.ToListAsync();
		}
		SqliteConnection.ClearAllPools();
		return photoEntities;
	}

	#region Test Images

	private static PhotoEntity Kenya()
	{
		return CreatePhotoEntity($"2005/08/13/2005.08.13_09.47.23-{Sha1HashFakes.Kenya}.jpg", Sha1HashFakes.Kenya, ExifDataFakes.Kenya());
	}

	private static PhotoEntity ItalyFlorence()
	{
		return CreatePhotoEntity($"2005/12/14/2005.12.14_14.39.47-{Sha1HashFakes.ItalyFlorence}.jpg", Sha1HashFakes.ItalyFlorence, ExifDataFakes.ItalyFlorence());
	}

	private static PhotoEntity ItalyArezzo1()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.28.39-{Sha1HashFakes.ItalyArezzo1}.jpg", Sha1HashFakes.ItalyArezzo1, ExifDataFakes.ItalyArezzo1());
	}

	private static PhotoEntity ItalyArezzo2()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.29.49-{Sha1HashFakes.ItalyArezzo2}.jpg", Sha1HashFakes.ItalyArezzo2, ExifDataFakes.ItalyArezzo2());
	}

	private static PhotoEntity ItalyArezzo3()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.38.20-{Sha1HashFakes.ItalyArezzo3}.jpg", Sha1HashFakes.ItalyArezzo3, ExifDataFakes.ItalyArezzo3());
	}

	private static PhotoEntity ItalyArezzo4()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.43.21-{Sha1HashFakes.ItalyArezzo4}.jpg", Sha1HashFakes.ItalyArezzo4, ExifDataFakes.ItalyArezzo4());
	}

	private static PhotoEntity ItalyArezzo5()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.44.01-{Sha1HashFakes.ItalyArezzo5}.jpg", Sha1HashFakes.ItalyArezzo5, ExifDataFakes.ItalyArezzo5());
	}

	private static PhotoEntity ItalyArezzo6()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.46.53-{Sha1HashFakes.ItalyArezzo6}.jpg", Sha1HashFakes.ItalyArezzo6, ExifDataFakes.ItalyArezzo6());
	}

	private static PhotoEntity ItalyArezzo7()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.52.15-{Sha1HashFakes.ItalyArezzo7}.jpg", Sha1HashFakes.ItalyArezzo7, ExifDataFakes.ItalyArezzo7());
	}

	private static PhotoEntity ItalyArezzo8()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_16.55.37-{Sha1HashFakes.ItalyArezzo8}.jpg", Sha1HashFakes.ItalyArezzo8, ExifDataFakes.ItalyArezzo8());
	}

	private static PhotoEntity ItalyArezzo9()
	{
		return CreatePhotoEntity($"2008/10/22/2008.10.22_17.00.07-{Sha1HashFakes.ItalyArezzo9}.jpg", Sha1HashFakes.ItalyArezzo9, ExifDataFakes.ItalyArezzo9());
	}

	private static PhotoEntity UnitedKingdom()
	{
		return CreatePhotoEntity($"2012/06/22/2012.06.22_19.52.31-{Sha1HashFakes.UnitedKingdom}.jpg", Sha1HashFakes.UnitedKingdom, ExifDataFakes.UnitedKingdom());
	}

	private static PhotoEntity Spain1()
	{
		return CreatePhotoEntity($"2015/04/10/2015.04.10_20.12.23-{Sha1HashFakes.Spain1}.jpg", Sha1HashFakes.Spain1, ExifDataFakes.Spain1());
	}

	private static PhotoEntity Spain2()
	{
		return CreatePhotoEntity($"2015/04/10/2015.04.10_20.12.23-{Sha1HashFakes.Spain2}.jpg", Sha1HashFakes.Spain2, ExifDataFakes.Spain2());
	}

	private static PhotoEntity NoPhotoTakenDate()
	{
		return CreatePhotoEntity($"no-photo-taken-date/{Sha1HashFakes.NoPhotoTakenDate}.jpg", Sha1HashFakes.NoPhotoTakenDate);
	}

	private static PhotoEntity NoGpsCoordinate()
	{
		return CreatePhotoEntity($"2008/07/16/2008.07.16_11.33.20-{Sha1HashFakes.NoGpsCoordinate}.jpg", Sha1HashFakes.NoGpsCoordinate, ExifDataFakes.NoGpsCoordinate());
	}

	private static PhotoEntity CreatePhotoEntity(string path, string sha1Hash, ExifData? exifData = null)
	{
		return PhotoEntityFakes.CreateWithExifData(MockFileSystemHelper.Path(path, true), exifData, sha1Hash);
	}

	private static PhotoEntity Amsterdam()
	{
		return CreatePhotoEntity($"2023/10/28/2023.10.28_17.05.59-{Sha1HashFakes.Amsterdam}.heic", Sha1HashFakes.Amsterdam, ExifDataFakes.CompanionsAmsterdam());
	}

	private static PhotoEntity Chios()
	{
		return CreatePhotoEntity($"2024/05/29/2024.05.29_06.01.21-{Sha1HashFakes.Chios}.heic", Sha1HashFakes.Chios, ExifDataFakes.CompanionsChios());
	}

	private static PhotoEntity Copenhagen()
	{
		return CreatePhotoEntity($"2023/11/11/2023.11.11_13.58.22-{Sha1HashFakes.Copenhagen}.heic", Sha1HashFakes.Copenhagen, ExifDataFakes.CompanionsCopenhagen());
	}

	private static PhotoEntity Hallstatt()
	{
		return CreatePhotoEntity($"2023/10/01/2023.10.01_19.00.06-{Sha1HashFakes.Hallstatt}.heic", Sha1HashFakes.Hallstatt, ExifDataFakes.CompanionsHallstatt());
	}

	private static PhotoEntity Leiden()
	{
		return CreatePhotoEntity($"2024/03/02/2024.03.02_10.50.27-{Sha1HashFakes.Leiden}.heic", Sha1HashFakes.Leiden, ExifDataFakes.CompanionsLeiden());
	}

	#endregion
}

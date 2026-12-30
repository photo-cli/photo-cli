namespace PhotoCli.Tests.IntegrationTests.PackageTests;

public class PhotoExifParserIntegrationTests
{
	public static TheoryData<string, DateTime?> FilePathWithExpectedPhotoTakenDate = new()
	{
		{ TestImagesPathHelper.ExifSubIfdDirectory.FilePath, TestImagesPathHelper.ExifSubIfdDirectory.PhotoTakenDate },
		{ TestImagesPathHelper.ExifIfd0Directory.FilePath, TestImagesPathHelper.ExifIfd0Directory.PhotoTakenDate },
		{ TestImagesPathHelper.ExifIfd0DirectoryHasNoDateTimeTag.FilePath, null },
		{ TestImagesPathHelper.DontHaveExifSubIdfAndExifIfd0Directory.FilePath, null },
		{ TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate },
		{ TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.PhotoTakenDate }
	};

	public static TheoryData<string, Coordinate?> PhotosWithGpsDataWithExpectedCoordinate = new()
	{
		{ TestImagesPathHelper.HasGpsCoordinate.FilePath, TestImagesPathHelper.HasGpsCoordinate.PhotoTakenCoordinate },
		{ TestImagesPathHelper.HasGpsDirectoryButNotHaveCoordinate.FilePath, null },
		{ TestImagesPathHelper.HasNoGpsCoordinateDirectory.FilePath, null },
		{ TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenCoordinate },
		{ TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.PhotoTakenCoordinate}
	};

	private readonly IExifParserService _sut;

	public PhotoExifParserIntegrationTests()
	{
		_sut = new ExifParserService(NullLogger<ExifParserService>.Instance, new System.IO.Abstractions.FileSystem(), ToolOptionFakes.Create(), new Statistics());
	}

	[Theory]
	[MemberData(nameof(FilePathWithExpectedPhotoTakenDate))]
	public void Photo_Taken_Date_Equals_To_Expected(string filePath, DateTime? dateExpected)
	{
		var photoExifData = _sut.Parse(filePath, true, false);
		photoExifData?.TakenDate.Should().Be(dateExpected);
	}

	[Theory]
	[MemberData(nameof(PhotosWithGpsDataWithExpectedCoordinate))]
	public void Coordinate_Equals_To_Expected(string filePath, Coordinate? coordinateExpected)
	{
		var exifData = _sut.Parse(filePath, false, true);
		exifData?.Coordinate.Should().Be(coordinateExpected);
	}

	[Fact]
	public void Parsing_A_Read_Only_Photo_Reads_Its_Exif_Data()
	{
		// As on a locked memory card or a read-only mount: the photo can be read, not written.
		var readOnlyFilePath = Path.Combine(Path.GetTempPath(), $"photo-cli-read-only-{Guid.NewGuid():N}.jpg");
		File.Copy(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, readOnlyFilePath);
		File.SetAttributes(readOnlyFilePath, FileAttributes.ReadOnly);
		try
		{
			var exifData = _sut.Parse(readOnlyFilePath, true, true);

			exifData.Should().NotBeNull();
			exifData!.TakenDate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate);
		}
		finally
		{
			File.SetAttributes(readOnlyFilePath, FileAttributes.Normal);
			File.Delete(readOnlyFilePath);
		}
	}

	[Fact]
	public void Parsing_A_Photo_With_Its_Exif_Data_Twice_Reads_The_First_One()
	{
		var exifData = ParseWithSecondExifBlock(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath);

		exifData.TakenDate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate);
		exifData.Coordinate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenCoordinate);
	}

	[Fact]
	public void Parsing_A_Photo_With_Two_Different_Exif_Blocks_Prefers_The_First_One()
	{
		var exifData = ParseWithSecondExifBlock(TestImagesPathHelper.ExifSubIfdDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath);

		exifData.TakenDate.Should().Be(TestImagesPathHelper.ExifSubIfdDirectory.PhotoTakenDate);
	}

	[Fact]
	public void Parsing_A_Photo_With_A_Coordinate_Only_In_Its_Second_Exif_Block_Reads_That_One()
	{
		var exifData = ParseWithSecondExifBlock(TestImagesPathHelper.HasNoGpsCoordinateDirectory.FilePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath);

		exifData.TakenDate.Should().Be(TestImagesPathHelper.HasNoGpsCoordinateDirectory.PhotoTakenDate);
		exifData.Coordinate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenCoordinate);
	}

	/// <summary>The date a photo was taken is better than the date a file was changed (`ExifIfd0`), whatever block it is in.</summary>
	[Theory]
	[MemberData(nameof(PhotosWithoutTheDateTheyWereTaken))]
	public void Parsing_A_Photo_With_A_Taken_Date_Only_In_Its_Second_Exif_Block_Reads_That_One(string filePath)
	{
		var exifData = ParseWithSecondExifBlock(filePath, TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath);

		exifData.TakenDate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate);
	}

	public static readonly TheoryData<string> PhotosWithoutTheDateTheyWereTaken =
	[
		TestImagesPathHelper.ExifIfd0DirectoryHasNoDateTimeTag.FilePath, TestImagesPathHelper.ExifIfd0Directory.FilePath,
	];

	private ExifData ParseWithSecondExifBlock(string photoPath, string secondExifBlockPhotoPath)
	{
		var filePath = Path.Combine(Path.GetTempPath(), $"photo-cli-two-exif-segments-{Guid.NewGuid():N}.jpg");
		File.WriteAllBytes(filePath, JpegExif.WithSecondBlock(File.ReadAllBytes(photoPath), File.ReadAllBytes(secondExifBlockPhotoPath)));
		try
		{
			var exifData = _sut.Parse(filePath, true, true);
			exifData.Should().NotBeNull();
			return exifData!;
		}
		finally
		{
			File.Delete(filePath);
		}
	}

	[Theory]
	[InlineData("not-existing-photo-path")]
	public void Parsing_A_Non_Existing_Photo_Path_Throws_FileNotFoundException(string filePath)
	{
		Assert.Throws<FileNotFoundException>(() => _sut.Parse(filePath, It.IsAny<bool>(), It.IsAny<bool>()));
	}
}

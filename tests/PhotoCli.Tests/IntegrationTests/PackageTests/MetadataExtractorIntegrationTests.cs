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
		// Some editors and phones write a second EXIF segment: the photo then has two of every EXIF directory.
		var filePath = Path.Combine(Path.GetTempPath(), $"photo-cli-two-exif-segments-{Guid.NewGuid():N}.jpg");
		File.WriteAllBytes(filePath, WithExifSegmentTwice(File.ReadAllBytes(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath)));
		try
		{
			var exifData = _sut.Parse(filePath, true, true);

			exifData.Should().NotBeNull();
			exifData!.TakenDate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenDate);
			exifData.Coordinate.Should().Be(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.PhotoTakenCoordinate);
		}
		finally
		{
			File.Delete(filePath);
		}
	}

	/// <summary>The JPEG with its EXIF segment (APP1 starting with "Exif") repeated right after itself.</summary>
	private static byte[] WithExifSegmentTwice(byte[] jpeg)
	{
		// After the start of image marker (2 bytes) come segments: 0xFF, a marker, then a big-endian length that counts itself and the data.
		var offset = 2;
		while (offset + 4 <= jpeg.Length && jpeg[offset] == 0xFF)
		{
			var marker = jpeg[offset + 1];
			var length = (jpeg[offset + 2] << 8) | jpeg[offset + 3];
			var segmentEnd = offset + 2 + length;
			const byte app1 = 0xE1;
			if (marker == app1 && length >= 6 && jpeg.AsSpan(offset + 4, 4).SequenceEqual("Exif"u8))
			{
				return [.. jpeg[..segmentEnd], .. jpeg[offset..segmentEnd], .. jpeg[segmentEnd..]];
			}
			offset = segmentEnd;
		}
		throw new InvalidOperationException("The test photo has no EXIF segment.");
	}

	[Theory]
	[InlineData("not-existing-photo-path")]
	public void Parsing_A_Non_Existing_Photo_Path_Throws_FileNotFoundException(string filePath)
	{
		Assert.Throws<FileNotFoundException>(() => _sut.Parse(filePath, It.IsAny<bool>(), It.IsAny<bool>()));
	}
}

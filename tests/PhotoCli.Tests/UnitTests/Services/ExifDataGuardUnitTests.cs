using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace PhotoCli.Tests.UnitTests.Services;

public class ExifDataGuardUnitTests
{
	private static readonly DateTime TakenDate = new(2020, 5, 17, 12, 0, 0);
	private static readonly Coordinate Coordinate = new(40.1, 30.2);

	private static readonly Photo Complete = PhotoFakes.WithSourcePathAndExifData("complete.jpg", ExifDataFakes.Create(TakenDate, Coordinate));
	private static readonly Photo NoDate = PhotoFakes.WithSourcePathAndExifData("no-date.jpg", ExifDataFakes.Create(null, Coordinate));
	private static readonly Photo NoCoordinate = PhotoFakes.WithSourcePathAndExifData("no-coordinate.jpg", ExifDataFakes.Create(TakenDate));
	private static readonly Photo Unreadable = PhotoFakes.WithSourcePathAndWithoutExifData("unreadable.jpg");

	private static ExifDataResult Result(AlbumDateRange? dateRange, params Photo[] photos) =>
		new(photos, photos.All(a => a.HasExifData), photos.All(a => a.HasTakenDateTime), photos.All(a => a.HasCoordinate), dateRange);

	private static ExifDataPreventReason Check(ExifDataResult exifDataResult, bool invalidFormat = false, bool noDate = false, bool noCoordinate = false, short? dayRange = null) =>
		ExifDataGuard.Check(NullLogger.Instance, exifDataResult, invalidFormat, noDate, noCoordinate, dayRange);

	private static IEnumerable<string> FileNames(ExifDataPreventReason reason, ExifDataResult exifDataResult) =>
		ExifDataGuard.PhotosOf(reason, exifDataResult).Select(photo => Path.GetFileName(photo.PhotoFile.SourcePath));

	[Fact]
	public void Check_GivenNothingToStopOn_ShouldNotPreventWhateverThePhotosLack()
	{
		Check(Result(null, Complete, NoDate, NoCoordinate, Unreadable)).Should().Be(ExifDataPreventReason.None);
	}

	[Fact]
	public void Check_GivenPhotosThatLackNothing_ShouldNotPrevent()
	{
		Check(Result(null, Complete), invalidFormat: true, noDate: true, noCoordinate: true).Should().Be(ExifDataPreventReason.None);
	}

	public static readonly TheoryData<bool, bool, bool, ExifDataPreventReason, string[]> PreventReasons = new()
	{
		// An unreadable file has neither a date nor a coordinate: its format is the reason, and the only photos to name.
		{ true, true, true, ExifDataPreventReason.InvalidFileFormat, ["unreadable.jpg"] },
		{ true, false, false, ExifDataPreventReason.InvalidFileFormat, ["unreadable.jpg"] },
		{ false, true, true, ExifDataPreventReason.NoCoordinateAndNoDate, ["no-date.jpg", "no-coordinate.jpg", "unreadable.jpg"] },
		{ false, true, false, ExifDataPreventReason.NoDate, ["no-date.jpg", "unreadable.jpg"] },
		{ false, false, true, ExifDataPreventReason.NoCoordinate, ["no-coordinate.jpg", "unreadable.jpg"] },
	};

	[Theory]
	[MemberData(nameof(PreventReasons))]
	public void CheckAndPhotosOf_GivenWhatToStopOn_ShouldGiveTheReasonAndThePhotosThatStopped(bool invalidFormat, bool noDate, bool noCoordinate, ExifDataPreventReason expectedReason,
		string[] expectedFileNames)
	{
		var exifDataResult = Result(null, Complete, NoDate, NoCoordinate, Unreadable);

		var reason = Check(exifDataResult, invalidFormat, noDate, noCoordinate);

		reason.Should().Be(expectedReason);
		FileNames(reason, exifDataResult).Should().Equal(expectedFileNames);
	}

	[Theory]
	[InlineData(ExifDataPreventReason.None)]
	[InlineData(ExifDataPreventReason.UnexpectedDateRange)]
	public void PhotosOf_GivenAReasonThatIsNotAboutSinglePhotos_ShouldBeEmpty(ExifDataPreventReason reason)
	{
		ExifDataGuard.PhotosOf(reason, Result(null, Complete, NoDate, NoCoordinate, Unreadable)).Should().BeEmpty();
	}

	/// <summary>Whole days between the first and the last photo: exactly the expected number is still allowed.</summary>
	[Theory]
	[InlineData(3, 0, ExifDataPreventReason.None)]
	[InlineData(3, 23, ExifDataPreventReason.None)]
	[InlineData(4, 0, ExifDataPreventReason.UnexpectedDateRange)]
	public void Check_GivenAnExpectedDayRange_ShouldPreventOnlyALongerOne(int days, int hours, ExifDataPreventReason expectedReason)
	{
		var dateRange = new AlbumDateRange(TakenDate, TakenDate.AddDays(days).AddHours(hours));

		Check(Result(dateRange, Complete), dayRange: 3).Should().Be(expectedReason);
	}

	[Fact]
	public void Check_GivenAnExpectedDayRangeWithoutAnyTakenDate_ShouldNotPrevent()
	{
		Check(Result(null, NoDate), dayRange: 1).Should().Be(ExifDataPreventReason.None);
	}

	[Fact]
	public void Check_ThatPrevents_ShouldLogThePathOfEveryPhotoThatStoppedIt()
	{
		var logger = new Mock<ILogger<ExifDataGuardUnitTests>>();
		var exifDataResult = Result(null, Complete, NoDate, NoCoordinate);

		ExifDataGuard.Check(logger.Object, exifDataResult, true, true, true, null);

		logger.VerifyAllLogStatementsAtLeastOnce(LogLevel.Error, false, $"No photo taken date: {NoDate.PhotoFile.SourcePath}", $"No coordinate: {NoCoordinate.PhotoFile.SourcePath}");
	}
}

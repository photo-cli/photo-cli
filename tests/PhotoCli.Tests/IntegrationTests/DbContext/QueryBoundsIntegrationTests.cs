namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// Boundaries of the photo queries the MCP tools and the list verb call: inclusive date ranges, limits and location text.
/// </summary>
public class QueryBoundsIntegrationTests : DbServiceIntegrationTestsBase
{
	#region End date

	[Fact]
	public async Task SearchPhotos_GivenEndDateOnTheLastRepresentableDay_ShouldIncludeEveryDatedPhoto()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 6, 1), 1), Dated(new DateTime(9999, 12, 31, 23, 59, 59), 2), Undated(3)]);

		var photos = await sut.SearchPhotos(null, new DateTime(9999, 12, 31), null, 10);

		Ids(photos).Should().Equal(2, 1);
	}

	[Fact]
	public async Task GetPhotosByDateRange_GivenEndDateOnTheLastRepresentableDay_ShouldIncludeEveryDatedPhoto()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 6, 1), 1), Dated(new DateTime(9999, 12, 31, 23, 59, 59), 2), Undated(3)]);

		var photos = await sut.GetPhotosByDateRange(new DateTime(2000, 1, 1), new DateTime(9999, 12, 31));

		Ids(photos).Should().BeEquivalentTo([1L, 2L]);
	}

	public static TheoryData<DateTime, long[]> EndDates = new()
	{
		// A date covers its whole day, up to its last tick.
		{ new DateTime(2020, 6, 1), [1, 2, 3] },
		// A time of day is the last instant included.
		{ new DateTime(2020, 6, 1, 10, 0, 0), [1] },
		{ new DateTime(2020, 6, 1, 23, 59, 59), [1, 2] },
	};

	[Theory]
	[MemberData(nameof(EndDates))]
	public async Task SearchPhotos_GivenEndDate_ShouldIncludeUpToTheEndOfThatDayOrThatTime(DateTime end, long[] expectedIds)
	{
		var sut = await DbServiceSetupWithPhotos(PhotosAroundTheEndOfADay());

		var photos = await sut.SearchPhotos(null, end, null, 10);

		Ids(photos).Should().BeEquivalentTo(expectedIds);
	}

	[Theory]
	[MemberData(nameof(EndDates))]
	public async Task GetPhotosByDateRange_GivenEndDate_ShouldIncludeUpToTheEndOfThatDayOrThatTime(DateTime end, long[] expectedIds)
	{
		var sut = await DbServiceSetupWithPhotos(PhotosAroundTheEndOfADay());

		var photos = await sut.GetPhotosByDateRange(null, end);

		Ids(photos).Should().BeEquivalentTo(expectedIds);
	}

	private static PhotoEntity[] PhotosAroundTheEndOfADay() =>
	[
		Dated(new DateTime(2020, 6, 1, 10, 0, 0), 1),
		Dated(new DateTime(2020, 6, 1, 23, 59, 59), 2),
		Dated(new DateTime(2020, 6, 1).AddDays(1).AddTicks(-1), 3),
		Dated(new DateTime(2020, 6, 2), 4),
		Dated(new DateTime(2020, 6, 2, 9, 0, 0), 5),
	];

	#endregion

	#region Date range

	[Fact]
	public async Task GetPhotosByDateRange_GivenOnlyStart_ShouldBeOpenEndedAndLeaveUndatedPhotosOut()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2019, 12, 31), 1), Dated(new DateTime(2020, 1, 1), 2), Dated(new DateTime(2030, 1, 1), 3), Undated(4)]);

		var photos = await sut.GetPhotosByDateRange(new DateTime(2020, 1, 1), null);

		Ids(photos).Should().BeEquivalentTo([2L, 3L]);
	}

	[Fact]
	public async Task GetPhotosByDateRange_GivenOnlyEnd_ShouldBeOpenStartedAndLeaveUndatedPhotosOut()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(1990, 1, 1), 1), Dated(new DateTime(2020, 1, 1), 2), Dated(new DateTime(2020, 1, 2), 3), Undated(4)]);

		var photos = await sut.GetPhotosByDateRange(null, new DateTime(2020, 1, 1));

		Ids(photos).Should().BeEquivalentTo([1L, 2L]);
	}

	[Fact]
	public async Task GetPhotosByDateRange_GivenNoDates_ShouldReturnEveryPhotoIncludingUndatedOnes()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 1, 1), 1), Undated(2)]);

		var photos = await sut.GetPhotosByDateRange(null, null);

		Ids(photos).Should().BeEquivalentTo([1L, 2L]);
	}

	[Fact]
	public async Task GetPhotosByDateRange_GivenStartAfterEnd_ShouldReturnNothing()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 1, 1), 1), Dated(new DateTime(2020, 1, 2), 2)]);

		var photos = await sut.GetPhotosByDateRange(new DateTime(2020, 1, 2), new DateTime(2020, 1, 1));

		photos.Should().BeEmpty();
	}

	#endregion

	#region Limit and order

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public async Task SearchPhotos_GivenNonPositiveLimit_ShouldReturnNothing(int limit)
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 1, 1), 1), Dated(new DateTime(2020, 1, 2), 2)]);

		var photos = await sut.SearchPhotos(null, null, null, limit);

		photos.Should().BeEmpty();
	}

	[Fact]
	public async Task SearchPhotos_GivenPhotosWithTheSameDateTaken_ShouldOrderThemByIdDescending()
	{
		var sameDate = new DateTime(2020, 1, 1, 12, 0, 0);
		var sut = await DbServiceSetupWithPhotos([Dated(sameDate, 2), Dated(sameDate, 3), Dated(sameDate, 1), Dated(new DateTime(2019, 1, 1), 4)]);

		var photos = await sut.SearchPhotos(null, null, null, 2);

		Ids(photos).Should().Equal(3, 2);
	}

	[Fact]
	public async Task SearchPhotos_GivenDateRangeLocationAndLimit_ShouldApplyThemAll()
	{
		var sut = await DbServiceSetupWithPhotos([
			Located("Paris, France", new DateTime(2020, 1, 1), 1),
			Located("Paris, France", new DateTime(2020, 2, 1), 2),
			Located("Paris, France", new DateTime(2020, 3, 1), 3),
			Located("London, UK", new DateTime(2020, 2, 15), 4),
			Located("Paris, France", new DateTime(2021, 1, 1), 5),
		]);

		var photos = await sut.SearchPhotos(new DateTime(2020, 1, 15), new DateTime(2020, 12, 31), "paris", 1);

		Ids(photos).Should().Equal(3);
	}

	#endregion

	#region Location

	public static TheoryData<string, long[]> LocationsWithLikeWildcards = new()
	{
		{ "%", [2] },
		{ "_", [3] },
		{ "\\", [4] },
		{ "100%", [2] },
		{ "a_b", [3] },
	};

	[Theory]
	[MemberData(nameof(LocationsWithLikeWildcards))]
	public async Task SearchPhotos_GivenLikeWildcardsInLocation_ShouldMatchThemLiterally(string location, long[] expectedIds)
	{
		var sut = await DbServiceSetupWithPhotos([
			Located("Paris, France", new DateTime(2020, 1, 1), 1),
			Located("Shop 100% Street", new DateTime(2020, 1, 1), 2),
			Located("Place a_b", new DateTime(2020, 1, 1), 3),
			Located("Back\\slash", new DateTime(2020, 1, 1), 4),
		]);

		var photos = await sut.SearchPhotos(null, null, location, 10);

		Ids(photos).Should().BeEquivalentTo(expectedIds);
	}

	[Theory]
	[InlineData("paris")]
	[InlineData("PARIS, fr")]
	public async Task SearchPhotos_GivenAsciiLocationInAnotherCase_ShouldMatch(string location)
	{
		var sut = await DbServiceSetupWithPhotos([Located("Paris, France", new DateTime(2020, 1, 1), 1), Located("London, UK", new DateTime(2020, 1, 1), 2)]);

		var photos = await sut.SearchPhotos(null, null, location, 10);

		Ids(photos).Should().Equal(1);
	}

	[Fact]
	public async Task SearchPhotos_GivenNonAsciiLetterInAnotherCase_ShouldNotMatchAsSqliteFoldsOnlyAsciiCase()
	{
		var sut = await DbServiceSetupWithPhotos([Located("München, Deutschland", new DateTime(2020, 1, 1), 1)]);

		(await sut.SearchPhotos(null, null, "münchen", 10)).Should().ContainSingle("ASCII letters are matched in any case");
		(await sut.SearchPhotos(null, null, "MÜNCHEN", 10)).Should().BeEmpty("SQLite's LIKE folds the case of ASCII letters only");
	}

	#endregion

	#region Helpers

	private static PhotoEntity Dated(DateTime dateTaken, long id) => PhotoEntityFakes.WithPhotoTakenDateAndId(dateTaken, id);

	private static PhotoEntity Undated(long id) => PhotoEntityFakes.WithoutPhotoTakenDateAndId(id);

	private static PhotoEntity Located(string reverseGeocodeFormatted, DateTime dateTaken, long id) =>
		PhotoEntityFakes.WithPhotoTakenDateAndId(dateTaken, id) with { ReverseGeocodeFormatted = reverseGeocodeFormatted };

	private static IEnumerable<long> Ids(IEnumerable<PhotoEntity> photos) => photos.Select(p => p.Id);

	private static async Task<DbService> DbServiceSetupWithPhotos(PhotoEntity[] existingPhotos)
	{
		var (dbService, archiveDbContextProvider) = DbServiceSetup();
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(existingPhotos);
		await archiveDbContext.SaveChangesAsync();
		return dbService;
	}

	#endregion
}

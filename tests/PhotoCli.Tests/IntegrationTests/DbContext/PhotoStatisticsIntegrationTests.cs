namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// Edge cases of <see cref="DbService.GetPhotoStatistics"/>, which get_statistics calls with the groupBy text an MCP client sends.
/// </summary>
public class PhotoStatisticsIntegrationTests : DbServiceIntegrationTestsBase
{
	[Theory]
	[InlineData(" MONTH ")]
	[InlineData("Month\t")]
	public async Task GetPhotoStatistics_GivenGroupByInAnyCaseWithSurroundingWhitespace_ShouldGroupByIt(string groupBy)
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 3, 1), 1), Dated(new DateTime(2020, 3, 9), 2), Dated(new DateTime(2020, 5, 1), 3)]);

		var rows = await sut.GetPhotoStatistics(groupBy);

		rows.Should().Equal(new PhotoStatisticsRow(2020, 3, null, 2), new PhotoStatisticsRow(2020, 5, null, 1));
	}

	[Fact]
	public async Task GetPhotoStatistics_GivenSameMonthInTwoYears_ShouldReturnARowForEachYear()
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2021, 3, 1), 1), Dated(new DateTime(2020, 3, 1), 2), Dated(new DateTime(2021, 3, 20), 3)]);

		var rows = await sut.GetPhotoStatistics("month");

		rows.Should().Equal(new PhotoStatisticsRow(2020, 3, null, 1), new PhotoStatisticsRow(2021, 3, null, 2));
	}

	[Theory]
	[InlineData("year")]
	[InlineData("month")]
	public async Task GetPhotoStatistics_GivenUndatedPhotos_ShouldLeaveThemOutOfTheDateRows(string groupBy)
	{
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 3, 1), 1), PhotoEntityFakes.WithoutPhotoTakenDateAndId(2)]);

		var rows = await sut.GetPhotoStatistics(groupBy);

		rows.Should().ContainSingle().Which.Count.Should().Be(1);
	}

	[Fact]
	public async Task GetPhotoStatistics_GivenNullGroupBy_ShouldReturnNoRowsInsteadOfThrowing()
	{
		// MCP clients can send a JSON null for groupBy, which the tool passes on.
		var sut = await DbServiceSetupWithPhotos([Dated(new DateTime(2020, 3, 1), 1)]);

		var rows = await sut.GetPhotoStatistics(null!);

		rows.Should().BeEmpty();
	}

	private static PhotoEntity Dated(DateTime dateTaken, long id) => PhotoEntityFakes.WithPhotoTakenDateAndId(dateTaken, id);

	private static async Task<DbService> DbServiceSetupWithPhotos(PhotoEntity[] existingPhotos)
	{
		var (dbService, archiveDbContextProvider) = DbServiceSetup();
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(existingPhotos);
		await archiveDbContext.SaveChangesAsync();
		return dbService;
	}
}

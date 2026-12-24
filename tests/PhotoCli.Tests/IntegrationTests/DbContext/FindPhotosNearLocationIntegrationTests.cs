namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// Edge cases of <see cref="DbService.FindPhotosNearLocation"/>, the common flows are in <see cref="McpDbServiceIntegrationTests"/>.
/// </summary>
public class FindPhotosNearLocationIntegrationTests : DbServiceIntegrationTestsBase
{
	[Fact]
	public async Task FindPhotosNearLocation_GivenAntipodalPhotoAndMaxRadius_ShouldReturnAFiniteDistance()
	{
		// The haversine of these antipodal points rounds just above 1, which made the distance NaN: kept, sorted first, and not serializable as JSON.
		var antipode = CreateWithCoordinate(57.35, 180, "antipode.jpg");
		var center = CreateWithCoordinate(-57.35, 0, "center.jpg");
		var sut = await DbServiceSetupWithPhotos([antipode, center]);

		var results = await sut.FindPhotosNearLocation(-57.35, 0, 20038, 10);

		results.Select(r => r.Path).Should().Equal("center.jpg", "antipode.jpg");
		results[0].DistanceKm.Should().Be(0);
		results[1].DistanceKm.Should().BeApproximately(20015.087, 0.001);
	}

	/// <summary>
	/// Photo at exactly this coordinate: <see cref="ExifDataFakes"/> rounds coordinates to the archive precision.
	/// </summary>
	private static PhotoEntity CreateWithCoordinate(double latitude, double longitude, string path)
	{
		return PhotoEntityFakes.CreateWithExifData(path) with { Latitude = latitude, Longitude = longitude };
	}

	private static async Task<DbService> DbServiceSetupWithPhotos(PhotoEntity[] existingPhotos)
	{
		var (dbService, archiveDbContextProvider) = DbServiceSetup();
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(existingPhotos);
		await archiveDbContext.SaveChangesAsync();
		return dbService;
	}
}

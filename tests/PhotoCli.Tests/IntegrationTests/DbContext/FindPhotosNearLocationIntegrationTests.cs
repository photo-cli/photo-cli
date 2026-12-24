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

	[Fact]
	public async Task FindPhotosNearLocation_GivenIntMaxValueLimit_ShouldReturnEveryPhotoInRange()
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "1.jpg"), CreateWithCoordinate(40.5, 30.0, "2.jpg"), CreateWithCoordinate(0, 0, "far.jpg")]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, 100.0, int.MaxValue);

		results.Select(r => r.Path).Should().Equal("1.jpg", "2.jpg");
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenNegativeLimit_ShouldReturnNothing()
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "1.jpg")]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, 100.0, -1);

		results.Should().BeEmpty();
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenZeroRadius_ShouldReturnThePhotoAtTheExactCoordinate()
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "exact.jpg"), CreateWithCoordinate(40.0001, 30.0, "near.jpg")]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, 0, 10);

		results.Should().ContainSingle().Which.Should().Match<PhotoNearLocationResult>(r => r.Path == "exact.jpg" && r.DistanceKm == 0);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(double.NaN)]
	public async Task FindPhotosNearLocation_GivenNegativeOrNaNRadius_ShouldReturnNothing(double radiusKm)
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "exact.jpg")]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, radiusKm, 10);

		results.Should().BeEmpty();
	}

	[Theory]
	[InlineData(double.NaN, 30.0)]
	[InlineData(40.0, double.NaN)]
	[InlineData(double.PositiveInfinity, 30.0)]
	[InlineData(40.0, double.NegativeInfinity)]
	public async Task FindPhotosNearLocation_GivenNonFiniteCenter_ShouldReturnNothing(double latitude, double longitude)
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "exact.jpg")]);

		var results = await sut.FindPhotosNearLocation(latitude, longitude, 100.0, 10);

		results.Should().BeEmpty();
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenCenterWestOfTheAntimeridian_ShouldReturnPhotosOnBothSides()
	{
		var westPhoto = CreateWithCoordinate(0.0, -179.9, "west.jpg");
		var eastPhoto = CreateWithCoordinate(0.0, 179.9, "east.jpg");
		var farPhoto = CreateWithCoordinate(0.0, 170.0, "far.jpg");
		var sut = await DbServiceSetupWithPhotos([eastPhoto, farPhoto, westPhoto]);

		var results = await sut.FindPhotosNearLocation(0.0, -179.95, 50.0, 10);

		results.Select(r => r.Path).Should().Equal("west.jpg", "east.jpg");
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenCenterNearTheSouthPole_ShouldReturnPhotosAcrossThePole()
	{
		var acrossThePole = CreateWithCoordinate(-89.9, 180.0, "across.jpg");
		var farPhoto = CreateWithCoordinate(-88.0, 0.0, "far.jpg");
		var sut = await DbServiceSetupWithPhotos([acrossThePole, farPhoto]);

		var results = await sut.FindPhotosNearLocation(-89.9, 0.0, 50.0, 10);

		results.Should().ContainSingle().Which.Path.Should().Be("across.jpg");
	}

	[Fact]
	public async Task FindPhotosNearLocation_ShouldRoundDistanceToMeters()
	{
		// Along a meridian the distance is the latitude difference in radians times the Earth radius.
		var justOverTheRadius = CreateWithCoordinate(40.0 + KilometersToLatitudeDegrees(10.0004), 30.0, "rounded-into-the-radius.jpg");
		var outside = CreateWithCoordinate(40.0 + KilometersToLatitudeDegrees(10.0006), 30.0, "outside.jpg");
		var inside = CreateWithCoordinate(40.0 + KilometersToLatitudeDegrees(1.23456), 30.0, "inside.jpg");
		var sut = await DbServiceSetupWithPhotos([justOverTheRadius, outside, inside]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, 10.0, 10);

		results.Select(r => (r.Path, r.DistanceKm)).Should().Equal(("inside.jpg", 1.235), ("rounded-into-the-radius.jpg", 10.0));
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("en-US")]
	[InlineData("")]
	public async Task FindPhotosNearLocation_GivenPhotosAtTheSameDistance_ShouldOrderThemByPathOrdinally(string cultureName)
	{
		var sut = await DbServiceSetupWithPhotos([CreateWithCoordinate(40.0, 30.0, "a.jpg"), CreateWithCoordinate(40.0, 30.0, "B.jpg"), CreateWithCoordinate(40.0, 30.0, "I.jpg"),
			CreateWithCoordinate(40.0, 30.0, "i.jpg")]);
		var currentCulture = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
		try
		{
			var results = await sut.FindPhotosNearLocation(40.0, 30.0, 10.0, 10);

			results.Select(r => r.Path).Should().Equal("B.jpg", "I.jpg", "a.jpg", "i.jpg");
		}
		finally
		{
			CultureInfo.CurrentCulture = currentCulture;
		}
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenLimitCuttingThroughTies_ShouldKeepTheFirstPhotosOfAFullSort()
	{
		var nearest = CreateWithCoordinate(40.0, 30.0, "nearest.jpg");
		var ties = new[] { "e.jpg", "D.jpg", "c.jpg", "B.jpg", "a.jpg" }.Select(path => CreateWithCoordinate(40.01, 30.0, path));
		var sut = await DbServiceSetupWithPhotos([..ties, nearest]);

		var results = await sut.FindPhotosNearLocation(40.0, 30.0, 10.0, 3);

		results.Select(r => r.Path).Should().Equal("nearest.jpg", "B.jpg", "D.jpg");
	}

	[Fact]
	public async Task FindPhotosNearLocation_GivenMorePhotosThanTheLimit_ShouldEqualTheNearestOfAFullSort()
	{
		const double latitude = 41.0;
		const double longitude = 29.0;
		const double radiusKm = 150.0;
		var random = new Random(20261223);
		var photos = Enumerable.Range(0, 2000)
			.Select(i => CreateWithCoordinate(latitude + (random.NextDouble() - 0.5) * 3, longitude + (random.NextDouble() - 0.5) * 3, $"{i}.jpg"))
			.ToList();
		var sut = await DbServiceSetupWithPhotos(photos.ToArray());

		var results = await sut.FindPhotosNearLocation(latitude, longitude, radiusKm, 500);

		var expected = photos
			.Select(p => (p.Path, DistanceKm: Math.Round(GeoMath.HaversineKm(latitude, longitude, p.Latitude!.Value, p.Longitude!.Value), 3)))
			.Where(p => p.DistanceKm <= radiusKm)
			.OrderBy(p => p.DistanceKm).ThenBy(p => p.Path, StringComparer.Ordinal)
			.Take(500)
			.ToList();
		expected.Should().HaveCount(500);
		results.Select(r => (r.Path, r.DistanceKm)).Should().Equal(expected);
	}

	private static double KilometersToLatitudeDegrees(double kilometers) => kilometers / 6371.0 * 180.0 / Math.PI;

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

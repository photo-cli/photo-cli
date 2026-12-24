namespace PhotoCli.Tests.UnitTests;

public class GeoMathUnitTests
{
	public static TheoryData<double, double, double> Circles = new()
	{
		{ 0, 0, 1 },
		{ 0, 0, 112 },
		{ 40, 30, 112 },
		{ 60, 10, 1000 },
		{ -75, 100, 500 },
		{ 85, -20, 400 },
	};

	[Theory]
	[MemberData(nameof(Circles))]
	public void BoundingBox_GivenCircle_ShouldContainEveryPointOnTheCircle(double latitude, double longitude, double radiusKm)
	{
		var (minLatitude, maxLatitude, minLongitude, maxLongitude) = GeoMath.BoundingBox(latitude, longitude, radiusKm);

		using (new AssertionScope())
		{
			for (var bearing = 0; bearing < 360; bearing += 5)
			{
				var (pointLatitude, pointLongitude) = Destination(latitude, longitude, radiusKm, bearing);
				GeoMath.HaversineKm(latitude, longitude, pointLatitude, pointLongitude).Should().BeApproximately(radiusKm, 1e-6);
				pointLatitude.Should().BeInRange(minLatitude - 1e-9, maxLatitude + 1e-9, $"bearing {bearing}");
				pointLongitude.Should().BeInRange(minLongitude - 1e-9, maxLongitude + 1e-9, $"bearing {bearing}");
			}
		}
	}

	[Fact]
	public void BoundingBox_GivenCircleAroundThePole_ShouldCoverEveryLongitude()
	{
		var box = GeoMath.BoundingBox(89.9, 0, 50);

		box.MaxLatitude.Should().Be(90);
		box.MinLongitude.Should().Be(-180);
		box.MaxLongitude.Should().Be(180);
	}

	[Fact]
	public void BoundingBox_GivenCircleCrossingTheAntimeridian_ShouldClampLongitude()
	{
		var box = GeoMath.BoundingBox(0, 179.95, 50);

		box.MaxLongitude.Should().Be(180);
		box.MinLongitude.Should().BeLessThan(179.95);
	}

	[Fact]
	public void BoundingBox_GivenCircleCrossingTheAntimeridianWestward_ShouldClampMinLongitude()
	{
		var box = GeoMath.BoundingBox(0, -179.95, 50);

		box.MinLongitude.Should().Be(-180);
		box.MaxLongitude.Should().BeGreaterThan(-179.95);
	}

	[Fact]
	public void BoundingBox_GivenCircleAroundTheSouthPole_ShouldCoverEveryLongitude()
	{
		var box = GeoMath.BoundingBox(-89.9, 0, 50);

		box.MinLatitude.Should().Be(-90);
		box.MinLongitude.Should().Be(-180);
		box.MaxLongitude.Should().Be(180);
	}

	[Fact]
	public void BoundingBox_GivenZeroRadius_ShouldCollapseToThePoint()
	{
		var box = GeoMath.BoundingBox(40, 30, 0);

		box.MinLatitude.Should().BeApproximately(40, 1e-12);
		box.MaxLatitude.Should().BeApproximately(40, 1e-12);
		box.MinLongitude.Should().BeApproximately(30, 1e-12);
		box.MaxLongitude.Should().BeApproximately(30, 1e-12);
	}

	[Fact]
	public void HaversineKm_GivenSamePoint_ShouldBeZero()
	{
		GeoMath.HaversineKm(48.8566, 2.3522, 48.8566, 2.3522).Should().Be(0);
	}

	[Fact]
	public void HaversineKm_GivenParisAndLondon_ShouldBeAbout343Km()
	{
		GeoMath.HaversineKm(48.8566, 2.3522, 51.5074, -0.1278).Should().BeApproximately(343.5, 0.5);
	}

	[Fact]
	public void HaversineKm_GivenPointsAcrossTheAntimeridian_ShouldTakeTheShortWay()
	{
		GeoMath.HaversineKm(0, 179.9, 0, -179.9).Should().BeApproximately(22.24, 0.01);
	}

	/// <summary>
	/// Half of the circumference of the sphere of <see cref="GeoMath.HaversineKm"/>.
	/// </summary>
	private const double HalfCircumferenceKm = Math.PI * 6371.0;

	[Theory]
	[InlineData(-57.35, 0, 57.35, 180)]
	[InlineData(57.35, 180, -57.35, 0)]
	[InlineData(0, 0, 0, 180)]
	[InlineData(90, 0, -90, 0)]
	[InlineData(45, -45.7, -45, 134.3)]
	public void HaversineKm_GivenAntipodalPoints_ShouldReturnHalfTheCircumference(double latitude1, double longitude1, double latitude2, double longitude2)
	{
		GeoMath.HaversineKm(latitude1, longitude1, latitude2, longitude2).Should().BeApproximately(HalfCircumferenceKm, 0.001);
	}

	[Fact]
	public void HaversineKm_GivenAntipodesOnAGrid_ShouldNeverReturnNaN()
	{
		// Rounding can push the haversine of antipodal points just above 1, the square root of 1 - a is then NaN.
		using (new AssertionScope())
		{
			foreach (var longitude in new[] { -179.3, -45.7, 0, 12.5, 150.9 })
			{
				var antipodeLongitude = longitude > 0 ? longitude - 180 : longitude + 180;
				for (var latitude = -89.0; latitude <= 89; latitude += 0.37)
				{
					GeoMath.HaversineKm(latitude, longitude, -latitude, antipodeLongitude).Should().BeApproximately(HalfCircumferenceKm, 0.001,
						string.Create(CultureInfo.InvariantCulture, $"({latitude}, {longitude})"));
				}
			}
		}
	}

	/// <summary>
	/// Point at a distance and bearing from a start point, on the sphere of <see cref="GeoMath.HaversineKm"/>.
	/// </summary>
	private static (double Latitude, double Longitude) Destination(double latitude, double longitude, double distanceKm, double bearingDegrees)
	{
		const double earthRadiusKm = 6371.0;
		var angularDistance = distanceKm / earthRadiusKm;
		var bearing = bearingDegrees * Math.PI / 180;
		var latitude1 = latitude * Math.PI / 180;
		var longitude1 = longitude * Math.PI / 180;
		var latitude2 = Math.Asin(Math.Sin(latitude1) * Math.Cos(angularDistance) + Math.Cos(latitude1) * Math.Sin(angularDistance) * Math.Cos(bearing));
		var longitude2 = longitude1 + Math.Atan2(Math.Sin(bearing) * Math.Sin(angularDistance) * Math.Cos(latitude1),
			Math.Cos(angularDistance) - Math.Sin(latitude1) * Math.Sin(latitude2));
		return (latitude2 * 180 / Math.PI, longitude2 * 180 / Math.PI);
	}
}

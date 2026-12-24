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

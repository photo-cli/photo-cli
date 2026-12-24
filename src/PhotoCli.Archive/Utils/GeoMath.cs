namespace PhotoCli.Archive.Utils;

public static class GeoMath
{
	private const double EarthRadiusKm = 6371.0;

	public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
	{
		var dLat = ToRad(lat2 - lat1);
		var dLon = ToRad(lon2 - lon1);
		var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
		        + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
		        * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
		// Rounding can push a just above 1 for antipodal points, the square root of 1 - a would then be NaN.
		a = Math.Clamp(a, 0, 1);
		return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
	}

	/// <summary>
	/// Latitude / longitude box containing every point within <paramref name="radiusKm"/> of the center (by <see cref="HaversineKm"/>), to pre-filter in SQL
	/// before the exact distance. Uses the same Earth radius as <see cref="HaversineKm"/> and the exact longitude span of the circle, so no point of the circle
	/// falls outside. The longitude span is the whole range when the circle contains a pole, and it is clamped to -180..180: near the antimeridian the circle
	/// continues on the other side, outside of the box.
	/// </summary>
	public static (double MinLatitude, double MaxLatitude, double MinLongitude, double MaxLongitude) BoundingBox(double latitude, double longitude, double radiusKm)
	{
		var angularRadius = radiusKm / EarthRadiusKm;
		var latitudeRadians = ToRad(latitude);
		var minLatitudeRadians = latitudeRadians - angularRadius;
		var maxLatitudeRadians = latitudeRadians + angularRadius;
		if (minLatitudeRadians <= -Math.PI / 2 || maxLatitudeRadians >= Math.PI / 2)
		{
			// The circle contains a pole: every longitude.
			return (Math.Max(-90, ToDegrees(minLatitudeRadians)), Math.Min(90, ToDegrees(maxLatitudeRadians)), -180, 180);
		}

		var longitudeDelta = ToDegrees(Math.Asin(Math.Sin(angularRadius) / Math.Cos(latitudeRadians)));
		return (ToDegrees(minLatitudeRadians), ToDegrees(maxLatitudeRadians), Math.Max(-180, longitude - longitudeDelta), Math.Min(180, longitude + longitudeDelta));
	}

	private static double ToRad(double degrees) => degrees * Math.PI / 180.0;

	private static double ToDegrees(double radians) => radians * 180.0 / Math.PI;
}

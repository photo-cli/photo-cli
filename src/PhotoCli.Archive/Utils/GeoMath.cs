namespace PhotoCli.Archive.Utils;

public static class GeoMath
{
	private const double EarthRadiusKm = 6371.0;
	private const double KmPerLatitudeDegree = 111.32;

	public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
	{
		var dLat = ToRad(lat2 - lat1);
		var dLon = ToRad(lon2 - lon1);
		var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
		        + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
		        * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
		return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
	}

	/// <summary>
	/// Approximate latitude / longitude box containing the circle, to pre-filter in SQL before the exact Haversine distance.
	/// Longitude span is widened to the whole range near the poles.
	/// </summary>
	public static (double MinLatitude, double MaxLatitude, double MinLongitude, double MaxLongitude) BoundingBox(double latitude, double longitude, double radiusKm)
	{
		var latitudeDelta = radiusKm / KmPerLatitudeDegree;
		var cosLatitude = Math.Cos(ToRad(latitude));
		var longitudeDelta = cosLatitude < 0.01 ? 180 : radiusKm / (KmPerLatitudeDegree * cosLatitude);
		return (latitude - latitudeDelta, latitude + latitudeDelta, Math.Max(-180, longitude - longitudeDelta), Math.Min(180, longitude + longitudeDelta));
	}

	private static double ToRad(double degrees) => degrees * Math.PI / 180.0;
}

using System.Diagnostics.CodeAnalysis;

namespace PhotoCli.Archive.McpTools;

/// <summary>
/// Argument checks and output formatting shared by the MCP tools. The tools are reachable by remote clients, so every argument is checked and every
/// result is bounded here, before it reaches the database or the response.
/// </summary>
internal static class McpToolFormatting
{
	/// <summary>Most results search_photos and find_near_location return, whatever limit the caller asks for.</summary>
	internal const int MaxResultLimit = 500;

	/// <summary>Most photos a list_photos_* tool returns; the rest are left out with a note.</summary>
	internal const int MaxListedPhotos = 500;

	/// <summary>Photos a list_photos_* tool reads: one more than it lists, to tell when more photos matched without reading them all.</summary>
	internal const int ListedPhotosToRead = MaxListedPhotos + 1;

	/// <summary>Most photos an open_* tool opens at once, it refuses larger sets.</summary>
	internal const int MaxOpenedPhotos = 200;

	/// <summary>Photos an open_* tool reads: one more than it opens, to tell when more photos matched without reading them all.</summary>
	internal const int OpenedPhotosToRead = MaxOpenedPhotos + 1;

	/// <summary>Half of the Earth's circumference: a larger radius covers the whole Earth anyway.</summary>
	internal const double MaxRadiusKm = 20_038;

	/// <summary>
	/// Parses an optional date argument. An empty value is no filter; a value that isn't a date is an error, never silently no filter.
	/// Photo taken dates are the camera's clock time without an offset, so the written date and time are kept: a 'Z' or an offset in the value doesn't
	/// shift it to the server's time zone.
	/// </summary>
	public static bool TryParseDate(string? value, string parameterName, out DateTime? date, [NotNullWhen(false)] out string? error)
	{
		error = null;
		date = null;
		if (string.IsNullOrWhiteSpace(value))
		{
			return true;
		}

		if (DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
		{
			date = parsed.DateTime;
			return true;
		}

		error = $"Invalid {parameterName} '{value}': use an ISO 8601 date, e.g. 2023-01-31.";
		return false;
	}

	/// <summary>
	/// Parses the start and end date arguments of the date range tools.
	/// </summary>
	public static bool TryParseDateRange(string? startDate, string? endDate, out DateTime? start, out DateTime? end, [NotNullWhen(false)] out string? error)
	{
		end = null;
		return TryParseDate(startDate, nameof(startDate), out start, out error) && TryParseDate(endDate, nameof(endDate), out end, out error);
	}

	/// <summary>
	/// Checks a coordinate and a search radius, and returns the radius capped at <see cref="MaxRadiusKm"/>.
	/// </summary>
	public static bool TryValidateLocation(double latitude, double longitude, double radiusKm, out double cappedRadiusKm, [NotNullWhen(false)] out string? error)
	{
		cappedRadiusKm = 0;
		error = null;
		if (double.IsNaN(latitude) || latitude is < -90 or > 90)
		{
			error = $"Invalid latitude {latitude}: use decimal degrees between -90 and 90.";
		}
		else if (double.IsNaN(longitude) || longitude is < -180 or > 180)
		{
			error = $"Invalid longitude {longitude}: use decimal degrees between -180 and 180.";
		}
		else if (double.IsNaN(radiusKm) || radiusKm <= 0)
		{
			error = $"Invalid radiusKm {radiusKm}: use a positive number of kilometers.";
		}

		if (error != null)
		{
			return false;
		}
		cappedRadiusKm = Math.Min(radiusKm, MaxRadiusKm);
		return true;
	}

	/// <summary>
	/// Limits a caller's result count to 1 – <see cref="MaxResultLimit"/>.
	/// </summary>
	public static int ClampLimit(int limit) => Math.Clamp(limit, 1, MaxResultLimit);

	/// <summary>
	/// Serializes photos for a list tool, read with <see cref="ListedPhotosToRead"/>. Over <see cref="MaxListedPhotos"/> photos, only the first ones are serialized,
	/// after a line saying more matched.
	/// </summary>
	public static string SerializePhotos(IReadOnlyCollection<PhotoEntity> photos)
	{
		var listed = photos.Take(MaxListedPhotos).Select(p => new { p.Path, p.DateTaken, p.ReverseGeocodeFormatted, p.Latitude, p.Longitude });
		var json = JsonSerializer.Serialize(listed, StaticOptions.McpToolOptions);
		return photos.Count > MaxListedPhotos
			? $"More than {MaxListedPhotos} photos matched, listing the first {MaxListedPhotos}. Narrow the query (a shorter date range, an album) to list the others.\n{json}"
			: json;
	}

	/// <summary>
	/// Error message when there are too many photos to open at once (the photos read with <see cref="OpenedPhotosToRead"/>), null when they can be opened.
	/// </summary>
	public static string? TooManyPhotosToOpen(int count) =>
		count > MaxOpenedPhotos ? $"More than {MaxOpenedPhotos} photos matched, open_* opens at most {MaxOpenedPhotos} at once. Narrow the query (a shorter date range, an album)." : null;
}

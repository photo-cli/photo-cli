namespace PhotoCli.Archive.McpTools;

internal static class McpToolFormatting
{
	public static DateTime? ParseDate(string? value)
	{
		return !string.IsNullOrWhiteSpace(value) && DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var date) ? date : null;
	}

	public static string SerializePhotos(IEnumerable<PhotoEntity> photos)
	{
		var result = photos.Select(p => new { p.Path, p.DateTaken, p.ReverseGeocodeFormatted, p.Latitude, p.Longitude });
		return JsonSerializer.Serialize(result, StaticOptions.McpToolOptions);
	}
}

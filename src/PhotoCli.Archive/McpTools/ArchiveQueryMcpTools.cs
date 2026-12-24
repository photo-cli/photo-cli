using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace PhotoCli.Archive.McpTools;

/// <summary>
/// Read-only MCP tools over the archive database: search, list, statistics and inline photo views.
/// Safe for remote transports, the tools only read the archive.
/// </summary>
[McpServerToolType]
public class ArchiveQueryMcpTools(IDbService dbService, IPhotoImageService photoImageService)
{
	private const int DefaultViewMaxDimension = 1280;
	private const int MaxAllowedViewDimension = 2048;
	private const int DefaultViewJpegQuality = 80;
	private const int DefaultViewMaxCount = 6;
	private const int MaxAllowedViewCount = 20;

	[McpServerTool(Name = "search_photos")]
	[Description("Search photos in the archive by date range, location text, or limit results. Returns photo paths, dates, and location info.")]
	public async Task<string> SearchPhotos(
		[Description("Start date filter in ISO 8601 format (e.g. 2023-01-01). Optional.")] string? startDate = null,
		[Description("End date filter in ISO 8601 format (e.g. 2023-12-31). Optional.")] string? endDate = null,
		[Description("Text to search in the reverse geocode address (e.g. 'Paris', 'France'), matched literally. Ignores the case of ASCII letters only. Optional.")] string? location = null,
		[Description("Maximum number of results to return, 1 to 500. Default is 50.")] int limit = 50)
	{
		if (!McpToolFormatting.TryParseDateRange(startDate, endDate, out var start, out var end, out var error))
		{
			return error;
		}

		var photos = await dbService.SearchPhotos(start, end, location, McpToolFormatting.ClampLimit(limit));
		return SerializePhotos(photos);
	}

	[McpServerTool(Name = "get_photo")]
	[Description("Get full metadata for a specific photo by its file path.")]
	public async Task<string> GetPhoto(
		[Description("The relative file path of the photo as stored in the archive (e.g. '2023/06/15/abc123.jpg').")] string filePath)
	{
		var photo = await dbService.GetPhotoByPath(filePath);

		if (photo == null)
			return $"No photo found with path: {filePath}";

		return JsonSerializer.Serialize(BuildFullMetadata(photo), StaticOptions.McpToolOptions);
	}

	private static object BuildFullMetadata(PhotoEntity photo) => new
	{
		photo.Id,
		photo.Path,
		photo.DateTaken,
		photo.Year,
		photo.Month,
		photo.Day,
		photo.Hour,
		photo.Minute,
		photo.Seconds,
		photo.Latitude,
		photo.Longitude,
		photo.ReverseGeocodeFormatted,
		photo.Address1,
		photo.Address2,
		photo.Address3,
		photo.Address4,
		photo.Address5,
		photo.Address6,
		photo.Address7,
		photo.Address8,
		photo.Sha1Hash,
		photo.CreatedAt,
	};

	[McpServerTool(Name = "list_albums")]
	[Description("List all albums in the archive with their id, name, type, creation date, and configuration.")]
	public async Task<string> ListAlbums()
	{
		var albums = await dbService.GetAllAlbums();
		var result = albums.Select(a => new { a.Id, a.Name, Type = a.Type.ToString(), a.CreatedAt, a.Configuration });
		return JsonSerializer.Serialize(result, StaticOptions.McpToolOptions);
	}

	[McpServerTool(Name = "get_statistics")]
	[Description("Get photo count statistics grouped by year, month, or address level. address1 to address4 are the first four parts of the reverse geocoded address, " +
		"from the largest area down (address1 is usually the country, address2 the region or city); location is the same as address1.")]
	public async Task<string> GetStatistics(
		[Description("How to group the statistics. One of: year, month, location, address1, address2, address3, address4. Default is year.")] string groupBy = "year")
	{
		// Checked first: the archive is never queried for an unknown value, and an IDbService decorator never gets the JSON null a client can send.
		if (!IsKnownGroupBy(groupBy))
		{
			return $"Unknown groupBy value '{groupBy}'. Use: year, month, location, address1, address2, address3, address4";
		}

		var rows = await dbService.GetPhotoStatistics(groupBy);
		return JsonSerializer.Serialize(rows, StaticOptions.McpToolOptions);
	}

	[McpServerTool(Name = "find_near_location")]
	[Description("Find photos taken near a GPS coordinate within a given radius. Uses Haversine distance formula.")]
	public async Task<string> FindNearLocation(
		[Description("Latitude of the center point (decimal degrees, e.g. 48.8566).")] double latitude,
		[Description("Longitude of the center point (decimal degrees, e.g. 2.3522).")] double longitude,
		[Description("Search radius in kilometers, more than 0. Default is 10.")] double radiusKm = 10,
		[Description("Maximum number of results to return, 1 to 500. Default is 20.")] int limit = 20)
	{
		if (!McpToolFormatting.TryValidateLocation(latitude, longitude, radiusKm, out var cappedRadiusKm, out var error))
		{
			return error;
		}

		var results = await dbService.FindPhotosNearLocation(latitude, longitude, cappedRadiusKm, McpToolFormatting.ClampLimit(limit));
		return JsonSerializer.Serialize(results, StaticOptions.McpToolOptions);
	}

	[McpServerTool(Name = "list_photos_by_album_id")]
	[Description("List photos belonging to an album by its numeric ID. Returns photo paths, dates, and location info, at most 500 photos.")]
	public async Task<string> ListPhotosByAlbumId(
		[Description("The numeric ID of the album.")] int albumId)
	{
		var albumPhotoResult = await dbService.GetAlbumPhotosById(albumId, McpToolFormatting.ListedPhotosToRead);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => SerializePhotos(albumPhotoResult.Photos),
			AlbumPhotoResultStatus.AlbumNotFound => $"Album with id {albumId} not found.",
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => $"Album with id {albumId} has invalid configuration.",
			_ => $"Unexpected error for album id {albumId}."
		};
	}

	[McpServerTool(Name = "list_photos_by_album_name")]
	[Description("List photos belonging to an album by its name. Returns photo paths, dates, and location info, at most 500 photos.")]
	public async Task<string> ListPhotosByAlbumName(
		[Description("The name of the album.")] string albumName)
	{
		var albumPhotoResult = await dbService.GetAlbumPhotosByName(albumName, McpToolFormatting.ListedPhotosToRead);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => SerializePhotos(albumPhotoResult.Photos),
			AlbumPhotoResultStatus.AlbumNotFound => $"Album with name '{albumName}' not found.",
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => $"Album with name '{albumName}' has invalid configuration.",
			_ => $"Unexpected error for album name '{albumName}'."
		};
	}

	[McpServerTool(Name = "list_photos_by_exact_date")]
	[Description("List photos matching an exact date (year, month, day). All parameters are optional for broader matching. Returns at most 500 photos.")]
	public async Task<string> ListPhotosByExactDate(
		[Description("The year to filter by (e.g. 2023). Optional.")] int? year = null,
		[Description("The month to filter by (1-12). Optional.")] byte? month = null,
		[Description("The day to filter by (1-31). Optional.")] byte? day = null)
	{
		var photos = await dbService.GetPhotosByDate(year, month, day, McpToolFormatting.ListedPhotosToRead);
		return SerializePhotos(photos);
	}

	[McpServerTool(Name = "list_photos_by_date_range")]
	[Description("List photos within a date range. Both start and end dates are inclusive. Returns at most 500 photos.")]
	public async Task<string> ListPhotosByDateRange(
		[Description("Start date in ISO 8601 format (e.g. 2023-01-01). Optional.")] string? startDate = null,
		[Description("End date in ISO 8601 format (e.g. 2023-12-31). Optional.")] string? endDate = null)
	{
		if (!McpToolFormatting.TryParseDateRange(startDate, endDate, out var start, out var end, out var error))
		{
			return error;
		}

		var photos = await dbService.GetPhotosByDateRange(start, end, McpToolFormatting.ListedPhotosToRead);
		return SerializePhotos(photos);
	}

	[McpServerTool(Name = "view_photo")]
	[Description("View a single photo inline in the chat. Returns the photo's full metadata plus a downscaled inline image (JPEG). Use this after narrowing down with search_photos / list_photos_* when the user wants to actually see a specific photo.")]
	public async Task<CallToolResult> ViewPhoto(
		[Description("The relative file path of the photo as stored in the archive (e.g. '2023/06/15/abc123.jpg').")] string filePath,
		[Description("Maximum long-edge size in pixels for the inline image. Default 1280, max 2048. Larger values increase the response payload.")] int? maxDimension = null,
		CancellationToken cancellationToken = default)
	{
		var photo = await dbService.GetPhotoByPath(filePath);
		if (photo == null)
			return TextResult($"No photo found with path: {filePath}");

		var content = new List<ContentBlock> { new TextContentBlock { Text = JsonSerializer.Serialize(BuildFullMetadata(photo), StaticOptions.McpToolOptions) } };
		await AppendImageBlock(content, photo.Path, ResolveMaxDimension(maxDimension), cancellationToken);
		return new CallToolResult { Content = content };
	}

	[McpServerTool(Name = "view_photos_by_exact_date")]
	[Description("View photos matching an exact date (year, month, day) inline in the chat as downscaled images. All date parameters are optional for broader matching. Returns up to maxCount images (default 6).")]
	public async Task<CallToolResult> ViewPhotosByExactDate(
		[Description("The year to filter by (e.g. 2023). Optional.")] int? year = null,
		[Description("The month to filter by (1-12). Optional.")] byte? month = null,
		[Description("The day to filter by (1-31). Optional.")] byte? day = null,
		[Description("Maximum number of photos to inline. Default 6, max 20.")] int maxCount = DefaultViewMaxCount,
		[Description("Maximum long-edge size in pixels for each inline image. Default 1280, max 2048.")] int? maxDimension = null,
		CancellationToken cancellationToken = default)
	{
		var viewCount = ViewCount(maxCount);
		var photos = await dbService.GetPhotosByDate(year, month, day, viewCount + 1);
		return await ViewPhotos(photos, viewCount, maxDimension, cancellationToken);
	}

	[McpServerTool(Name = "view_photos_by_date_range")]
	[Description("View photos within a date range inline in the chat as downscaled images. Both start and end dates are inclusive. Returns up to maxCount images (default 6).")]
	public async Task<CallToolResult> ViewPhotosByDateRange(
		[Description("Start date in ISO 8601 format (e.g. 2023-01-01). Optional.")] string? startDate = null,
		[Description("End date in ISO 8601 format (e.g. 2023-12-31). Optional.")] string? endDate = null,
		[Description("Maximum number of photos to inline. Default 6, max 20.")] int maxCount = DefaultViewMaxCount,
		[Description("Maximum long-edge size in pixels for each inline image. Default 1280, max 2048.")] int? maxDimension = null,
		CancellationToken cancellationToken = default)
	{
		if (!McpToolFormatting.TryParseDateRange(startDate, endDate, out var start, out var end, out var error))
		{
			return TextResult(error);
		}

		var viewCount = ViewCount(maxCount);
		var photos = await dbService.GetPhotosByDateRange(start, end, viewCount + 1);
		return await ViewPhotos(photos, viewCount, maxDimension, cancellationToken);
	}

	[McpServerTool(Name = "view_photos_by_album_id")]
	[Description("View photos belonging to an album by its numeric ID inline in the chat as downscaled images. Returns up to maxCount images (default 6).")]
	public async Task<CallToolResult> ViewPhotosByAlbumId(
		[Description("The numeric ID of the album.")] int albumId,
		[Description("Maximum number of photos to inline. Default 6, max 20.")] int maxCount = DefaultViewMaxCount,
		[Description("Maximum long-edge size in pixels for each inline image. Default 1280, max 2048.")] int? maxDimension = null,
		CancellationToken cancellationToken = default)
	{
		var viewCount = ViewCount(maxCount);
		var albumPhotoResult = await dbService.GetAlbumPhotosById(albumId, viewCount + 1);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => await ViewPhotos(albumPhotoResult.Photos, viewCount, maxDimension, cancellationToken),
			AlbumPhotoResultStatus.AlbumNotFound => TextResult($"Album with id {albumId} not found."),
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => TextResult($"Album with id {albumId} has invalid configuration."),
			_ => TextResult($"Unexpected error for album id {albumId}.")
		};
	}

	[McpServerTool(Name = "view_photos_by_album_name")]
	[Description("View photos belonging to an album by its name inline in the chat as downscaled images. Returns up to maxCount images (default 6).")]
	public async Task<CallToolResult> ViewPhotosByAlbumName(
		[Description("The name of the album.")] string albumName,
		[Description("Maximum number of photos to inline. Default 6, max 20.")] int maxCount = DefaultViewMaxCount,
		[Description("Maximum long-edge size in pixels for each inline image. Default 1280, max 2048.")] int? maxDimension = null,
		CancellationToken cancellationToken = default)
	{
		var viewCount = ViewCount(maxCount);
		var albumPhotoResult = await dbService.GetAlbumPhotosByName(albumName, viewCount + 1);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => await ViewPhotos(albumPhotoResult.Photos, viewCount, maxDimension, cancellationToken),
			AlbumPhotoResultStatus.AlbumNotFound => TextResult($"Album with name '{albumName}' not found."),
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => TextResult($"Album with name '{albumName}' has invalid configuration."),
			_ => TextResult($"Unexpected error for album name '{albumName}'.")
		};
	}

	/// <summary>
	/// Photos a view tool inlines, 1 to <see cref="MaxAllowedViewCount"/>. The tools read one more photo, in date order, to tell when more matched.
	/// </summary>
	private static int ViewCount(int maxCount) => Math.Clamp(maxCount, 1, MaxAllowedViewCount);

	private async Task<CallToolResult> ViewPhotos(List<PhotoEntity> photos, int viewCount, int? maxDimension, CancellationToken cancellationToken)
	{
		if (photos.Count == 0)
			return TextResult("No photos found to view.");

		var selected = photos.OrderBy(p => p.DateTaken ?? p.CreatedAt).Take(viewCount).ToList();

		var header = photos.Count > selected.Count
			? $"More than {selected.Count} {(selected.Count == 1 ? "photo" : "photos")} matched, showing the first {selected.Count} inline in date order. "
				+ $"Narrow the query or raise maxCount (max {MaxAllowedViewCount}) for more."
			: $"Showing {selected.Count} photo(s) inline in date order.";

		var content = new List<ContentBlock>
		{
			new TextContentBlock { Text = header },
			new TextContentBlock { Text = SerializePhotos(selected) },
		};

		var resolvedDimension = ResolveMaxDimension(maxDimension);
		foreach (var photo in selected)
		{
			content.Add(new TextContentBlock { Text = photo.Path });
			await AppendImageBlock(content, photo.Path, resolvedDimension, cancellationToken);
		}

		return new CallToolResult { Content = content };
	}

	private async Task AppendImageBlock(List<ContentBlock> content, string relativePath, int maxDimension, CancellationToken cancellationToken)
	{
		var image = await photoImageService.LoadAndResize(relativePath, maxDimension, DefaultViewJpegQuality, cancellationToken);
		if (image.Status == PhotoImageStatus.Successful && image.Bytes != null)
		{
			content.Add(ImageContentBlock.FromBytes(image.Bytes, image.MimeType ?? "image/jpeg"));
		}
		else
		{
			content.Add(new TextContentBlock { Text = image.ErrorMessage ?? $"Could not load image: {relativePath}" });
		}
	}

	private static int ResolveMaxDimension(int? maxDimension) =>
		maxDimension is > 0 ? Math.Min(maxDimension.Value, MaxAllowedViewDimension) : DefaultViewMaxDimension;

	private static CallToolResult TextResult(string text) => new() { Content = [new TextContentBlock { Text = text }] };

	private static string SerializePhotos(IReadOnlyCollection<PhotoEntity> photos) => McpToolFormatting.SerializePhotos(photos);

	// Null-safe: the SDK binds a JSON null to groupBy instead of its default.
	private static bool IsKnownGroupBy([NotNullWhen(true)] string? groupBy) =>
		groupBy?.Trim().ToLowerInvariant() is "year" or "month" or "location" or "address1" or "address2" or "address3" or "address4";
}

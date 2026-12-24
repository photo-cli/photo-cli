using System.ComponentModel;
using ModelContextProtocol.Server;

namespace PhotoCli.Archive.McpTools;

/// <summary>
/// MCP tools that act on the machine running the server: they open original photos in the local viewer (macOS Preview).
/// Register them only on local transports (stdio). A remote client must never be able to start processes on the host.
/// </summary>
[McpServerToolType]
public class ArchiveLocalMcpTools(IDbService dbService, IProcessLauncher processLauncher, IArchivePathResolver archivePathResolver)
{
	[McpServerTool(Name = "open_photos_by_album_id")]
	[Description("Open photos belonging to an album by its numeric ID in the default viewer (macOS Preview).")]
	public async Task<string> OpenPhotosByAlbumId(
		[Description("The numeric ID of the album.")] int albumId)
	{
		var albumPhotoResult = await dbService.GetAlbumPhotosById(albumId, McpToolFormatting.OpenedPhotosToRead);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => await OpenPhotos(albumPhotoResult.Photos),
			AlbumPhotoResultStatus.AlbumNotFound => $"Album with id {albumId} not found.",
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => $"Album with id {albumId} has invalid configuration.",
			_ => $"Unexpected error for album id {albumId}."
		};
	}

	[McpServerTool(Name = "open_photos_by_album_name")]
	[Description("Open photos belonging to an album by its name in the default viewer (macOS Preview).")]
	public async Task<string> OpenPhotosByAlbumName(
		[Description("The name of the album.")] string albumName)
	{
		var albumPhotoResult = await dbService.GetAlbumPhotosByName(albumName, McpToolFormatting.OpenedPhotosToRead);
		return albumPhotoResult.Status switch
		{
			AlbumPhotoResultStatus.Successful => await OpenPhotos(albumPhotoResult.Photos),
			AlbumPhotoResultStatus.AlbumNotFound => $"Album with name '{albumName}' not found.",
			AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat => $"Album with name '{albumName}' has invalid configuration.",
			_ => $"Unexpected error for album name '{albumName}'."
		};
	}

	[McpServerTool(Name = "open_photos_by_exact_date")]
	[Description("Open photos matching an exact date (year, month, day) in the default viewer (macOS Preview). All parameters are optional for broader matching.")]
	public async Task<string> OpenPhotosByExactDate(
		[Description("The year to filter by (e.g. 2023). Optional.")] int? year = null,
		[Description("The month to filter by (1-12). Optional.")] byte? month = null,
		[Description("The day to filter by (1-31). Optional.")] byte? day = null)
	{
		var photos = await dbService.GetPhotosByDate(year, month, day, McpToolFormatting.OpenedPhotosToRead);
		return await OpenPhotos(photos);
	}

	[McpServerTool(Name = "open_photos_by_date_range")]
	[Description("Open photos within a date range in the default viewer (macOS Preview). Both start and end dates are inclusive.")]
	public async Task<string> OpenPhotosByDateRange(
		[Description("Start date in ISO 8601 format (e.g. 2023-01-01). Optional.")] string? startDate = null,
		[Description("End date in ISO 8601 format (e.g. 2023-12-31). Optional.")] string? endDate = null)
	{
		if (!McpToolFormatting.TryParseDateRange(startDate, endDate, out var start, out var end, out var error))
		{
			return error;
		}

		var photos = await dbService.GetPhotosByDateRange(start, end, McpToolFormatting.OpenedPhotosToRead);
		return await OpenPhotos(photos);
	}

	private async Task<string> OpenPhotos(List<PhotoEntity> photos)
	{
		if (photos.Count == 0)
		{
			return "No photos found to open.";
		}

		var tooManyPhotos = McpToolFormatting.TooManyPhotosToOpen(photos.Count);
		if (tooManyPhotos != null)
		{
			return tooManyPhotos;
		}

		if (!archivePathResolver.HasArchiveRoot)
		{
			return "Archive path is missing.";
		}

		var photoPaths = photos.Select(p => archivePathResolver.Resolve(p.Path)).OfType<string>().ToList();
		if (photoPaths.Count == 0)
		{
			return "No photo paths are inside the archive folder.";
		}

		try
		{
			await processLauncher.Launch(photoPaths);
		}
		catch (PhotoCliException ex)
		{
			return $"Could not open the photos: {ex.Message}";
		}
		return $"Opened {photoPaths.Count} photo(s) in the default viewer.";
	}
}

using System.IO.Abstractions;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using PhotoCli.Archive.Utils.Logging;
using Directory = MetadataExtractor.Directory;

namespace PhotoCli.Archive.Services.Implementations;

public class ExifParserService : IExifParserService
{
	private readonly IFileSystem _fileSystem;
	private readonly ILogger<ExifParserService> _logger;
	private readonly ToolOptions _options;
	private readonly Statistics _statistics;
	private readonly int _coordinatePrecision;

	public ExifParserService(ILogger<ExifParserService> logger, IFileSystem fileSystem, ToolOptions options, Statistics statistics)
	{
		_logger = logger;
		_fileSystem = fileSystem;
		_options = options;
		_statistics = statistics;
		_coordinatePrecision = options.CoordinatePrecision;
	}

	public ExifData? Parse(string filePath, bool parseDateTime, bool parseCoordinate)
	{
		// Read access only: without it the stream asks for write access too, which a photo on a read-only source (locked card, read-only mount) refuses.
		var fileStream = _fileSystem.FileStream.New(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
		IReadOnlyList<Directory> fileDataDirectories;
		using (fileStream)
		{
			try
			{
				fileDataDirectories = ImageMetadataReader.ReadMetadata(fileStream);
			}
			catch (ImageProcessingException imageProcessingException)
			{
				_logger.LogInformation(imageProcessingException, "MetadataExtractor, invalid format: {Path}", filePath);
				++_statistics.InvalidFormatError;
				return null;
			}
			catch (Exception exception)
			{
				_logger.LogInformation(exception, "MetadataExtractor, unexpected exception: {Path}", filePath);
				++_statistics.InternalError;
				return null;
			}
		}

		DateTime? photoTaken = null;
		if (parseDateTime)
			photoTaken = ParseExifSubIfdDirectory(fileDataDirectories, filePath) ?? ParseExifIfd0Directory(fileDataDirectories, filePath);

		Coordinate? coordinate = null;
		if (parseCoordinate)
			coordinate = ParseCoordinate(fileDataDirectories, filePath);

		if (photoTaken.HasValue && coordinate != null)
			++_statistics.PhotoThatHasTakenDateAndCoordinate;
		else if (photoTaken.HasValue)
			++_statistics.PhotoThatHasTakenDateButNoCoordinate;
		else if (coordinate != null)
			++_statistics.PhotoThatHasCoordinateButNoTakenDate;
		else
			++_statistics.PhotoThatNoCoordinateAndNoTakenDate;

		return new ExifData(photoTaken, coordinate, _options.AddressSeparator);
	}

	// A photo can have more than one directory of a kind (a second EXIF segment written by an editor or a phone): the first one with the value is used.

	private Coordinate? ParseCoordinate(IEnumerable<Directory> fileDataDirectories, string filePath)
	{
		foreach (var gpsDirectory in fileDataDirectories.OfType<GpsDirectory>())
		{
			if (gpsDirectory.TryGetGeoLocation(out var geoLocation))
			{
				return new Coordinate(Math.Round(geoLocation.Latitude, _coordinatePrecision), Math.Round(geoLocation.Longitude, _coordinatePrecision));
			}
		}

		_logger.LogWarningWithPath("No coordinate found on `Gps` directory", filePath);
		return null;
	}

	private DateTime? ParseExifSubIfdDirectory(IEnumerable<Directory> fileDataDirectories, string filePath)
	{
		_logger.LogDebug("First looking for `ExifSubIfd` directory for {FilePath}", filePath);
		var exifSubIfdDirectories = fileDataDirectories.OfType<ExifSubIfdDirectory>().ToList();
		if (exifSubIfdDirectories.Count == 0)
		{
			_logger.LogDebug("No `ExifSubIfd` directory found on {FilePath}", filePath);
			return null;
		}

		foreach (var tag in new[] { ExifDirectoryBase.TagDateTimeOriginal, ExifDirectoryBase.TagDateTimeDigitized })
		{
			foreach (var exifSubIfdDirectory in exifSubIfdDirectories)
			{
				if (exifSubIfdDirectory.TryGetDateTime(tag, out var parsedDateTime))
				{
					return parsedDateTime;
				}
			}
		}

		_logger.LogDebug("No datetime found on tags `TagDateTimeOriginal`, `TagDateTimeDigitized` in {FilePath}", filePath);
		return null;
	}

	private DateTime? ParseExifIfd0Directory(IEnumerable<Directory> fileDataDirectories, string filePath)
	{
		_logger.LogDebug("Alternatively looking for `ExifIfd0` directory for {FilePath}", filePath);
		var exifIfd0Directories = fileDataDirectories.OfType<ExifIfd0Directory>().ToList();
		if (exifIfd0Directories.Count == 0)
		{
			_logger.LogDebug("No `ExifIfd0` directory found on {FilePath}", filePath);
			return null;
		}

		foreach (var exifIfd0Directory in exifIfd0Directories)
		{
			if (exifIfd0Directory.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var parsedDateTime))
			{
				return parsedDateTime;
			}
		}

		_logger.LogDebug("No datetime found on tag `TagDateTime` in {FilePath}", filePath);
		return null;
	}
}

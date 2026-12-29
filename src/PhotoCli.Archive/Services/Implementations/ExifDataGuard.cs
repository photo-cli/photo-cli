namespace PhotoCli.Archive.Services.Implementations;

/// <summary>Why the photos of a run must not be processed.</summary>
public enum ExifDataPreventReason
{
	None,
	InvalidFileFormat,
	NoCoordinateAndNoDate,
	NoDate,
	NoCoordinate,
	UnexpectedDateRange,
}

/// <summary>
/// The checks a run makes on the EXIF data of its photos before it changes anything: photos in an invalid format, without a taken date or a coordinate (each
/// only when the caller chose to stop on it), and a range of taken dates wider than expected.
/// </summary>
public static class ExifDataGuard
{
	public static ExifDataPreventReason Check(ILogger logger, ExifDataResult exifDataResult, bool preventOnInvalidFileFormat, bool preventOnNoPhotoTakenDate, bool preventOnNoCoordinate,
		short? expectedDayRange)
	{
		if (!exifDataResult.AllPhotosAreValid && preventOnInvalidFileFormat)
		{
			logger.LogDebug("Prevented process because invalid file format action set to prevent process");
			foreach (var photo in exifDataResult.Photos.Where(w => !w.HasExifData))
			{
				logger.LogError("Photo is in invalid file format: {Path}", photo.PhotoFile.SourcePath);
			}
			return ExifDataPreventReason.InvalidFileFormat;
		}

		var noPhotoTakenDate = !exifDataResult.AllPhotosHasPhotoTaken && preventOnNoPhotoTakenDate;
		if (noPhotoTakenDate)
		{
			logger.LogDebug("Prevented process because no photo taken date action set to prevent process");
			foreach (var photo in exifDataResult.Photos.Where(w => !w.HasTakenDateTime))
			{
				logger.LogError("No photo taken date: {Path}", photo.PhotoFile.SourcePath);
			}
		}

		var noCoordinate = !exifDataResult.AllPhotosHasCoordinate && preventOnNoCoordinate;
		if (noCoordinate)
		{
			logger.LogDebug("Prevented process because no coordinate action set to prevent process");
			foreach (var photo in exifDataResult.Photos.Where(w => !w.HasCoordinate))
			{
				logger.LogError("No coordinate: {Path}", photo.PhotoFile.SourcePath);
			}
		}

		if (noPhotoTakenDate && noCoordinate)
		{
			return ExifDataPreventReason.NoCoordinateAndNoDate;
		}
		if (noPhotoTakenDate)
		{
			return ExifDataPreventReason.NoDate;
		}
		if (noCoordinate)
		{
			return ExifDataPreventReason.NoCoordinate;
		}

		if (expectedDayRange != null && exifDataResult.DateRange != null)
		{
			var range = exifDataResult.DateRange.End - exifDataResult.DateRange.Start;
			if (range.Days > expectedDayRange)
			{
				logger.LogCritical("{ExpectedDayRange} is exceeded with a {DateRange} of days", expectedDayRange, range.Days);
				return ExifDataPreventReason.UnexpectedDateRange;
			}
		}
		return ExifDataPreventReason.None;
	}

	/// <summary>The photos a run stopped for: the ones <see cref="Check"/> logged for <paramref name="preventReason"/>.</summary>
	public static IReadOnlyList<Photo> PhotosOf(ExifDataPreventReason preventReason, ExifDataResult exifDataResult)
	{
		Func<Photo, bool>? stops = preventReason switch
		{
			ExifDataPreventReason.InvalidFileFormat => photo => !photo.HasExifData,
			ExifDataPreventReason.NoCoordinateAndNoDate => photo => !photo.HasTakenDateTime || !photo.HasCoordinate,
			ExifDataPreventReason.NoDate => photo => !photo.HasTakenDateTime,
			ExifDataPreventReason.NoCoordinate => photo => !photo.HasCoordinate,
			_ => null,
		};
		return stops == null ? [] : exifDataResult.Photos.Where(stops).ToList();
	}
}

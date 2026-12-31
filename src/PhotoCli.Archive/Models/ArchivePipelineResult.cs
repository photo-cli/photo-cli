namespace PhotoCli.Archive.Models;

/// <summary>How a run of the archive pipeline ended.</summary>
public enum ArchivePipelineStatus
{
	Success,
	InputFolderNotExists,
	NoPhotoFound,
	PhotosWithInvalidFileFormat,
	PhotosWithNoCoordinateAndNoDate,
	PhotosWithNoDate,
	PhotosWithNoCoordinate,
	PhotosWithUnexpectedDateRange,

	/// <summary>A date range album was asked for and no photo has a taken date.</summary>
	NoDateRangeFoundOnPhotos,

	/// <summary>The archive already has an album with the name of the album to create.</summary>
	AlbumNameMustBeUnique,
	AlbumNotFound,
	PhotosWithMissingReverseGeocode,

	/// <summary>A copied file is missing or differs from its source.</summary>
	FileVerifyErrors,
	PhotosNotSaved,
	AlbumExists,
	NoPhotosToAddInAlbum,
	AlbumNotSaved,
	ExistingAlbumConfigurationNotValid,
}

/// <param name="Status">How the run ended; everything but <see cref="ArchivePipelineStatus.Success"/> stopped it.</param>
/// <param name="ArchivedPhotos">
/// The photos the run copied into the archive folder, or found there without a record (without ids on a dry run), empty when it stopped before saving them. A photo
/// copied again because its file was missing is the record it already had, with its id, creation date and address.
/// </param>
/// <param name="StoppedByPhotoPaths">
/// Source paths of the photos that stopped the run: those in an invalid format, without a taken date or without a coordinate, when the options stop on them.
/// Empty for every other status.
/// </param>
public record ArchivePipelineResult(ArchivePipelineStatus Status, IReadOnlyList<PhotoEntity> ArchivedPhotos, IReadOnlyList<string> StoppedByPhotoPaths)
{
	public ArchivePipelineResult(ArchivePipelineStatus status, IReadOnlyList<PhotoEntity> archivedPhotos) : this(status, archivedPhotos, [])
	{
	}

	public bool IsSuccess => Status == ArchivePipelineStatus.Success;

	public static ArchivePipelineResult Stopped(ArchivePipelineStatus status, IReadOnlyList<string>? stoppedByPhotoPaths = null) => new(status, [], stoppedByPhotoPaths ?? []);
}

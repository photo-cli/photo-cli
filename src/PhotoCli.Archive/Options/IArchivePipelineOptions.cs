namespace PhotoCli.Archive.Options;

/// <summary>
/// What <see cref="IArchivePipeline"/> does with the photos of a folder: the options of the archive verb that don't depend on the command line, so another
/// application archives photos the same way.
/// </summary>
public interface IArchivePipelineOptions : IActionableReverseGeocodeOptions
{
	/// <summary>Goes through every step and reports what would happen, without copying files or saving photos and albums.</summary>
	bool IsDryRun { get; }

	ArchiveInvalidFormatAction InvalidFileFormatAction { get; }
	ArchiveNoPhotoTakenDateAction NoPhotoTakenDateAction { get; }
	ArchiveNoCoordinateAction NoCoordinateAction { get; }

	/// <summary>Stops when the photos span more days than this; no limit when null.</summary>
	short? ExpectedDayRange { get; }

	/// <summary>Kind of the album the photos are linked to, with <see cref="AlbumNameNew"/> or <see cref="AlbumIdUpdate"/>; no album when null.</summary>
	ArchiveAlbumType? AlbumType { get; }

	/// <summary>Name of the album to create for the photos.</summary>
	string? AlbumNameNew { get; }

	/// <summary>Id of the existing album to add the photos to.</summary>
	int? AlbumIdUpdate { get; }

	/// <summary>Creates an album for every address level of the photos; needs a reverse geocode provider.</summary>
	bool AutoReverseGeocodeAlbum { get; }

	/// <summary>Deletes the source files of the photos that were archived.</summary>
	bool DeleteSource { get; }
}

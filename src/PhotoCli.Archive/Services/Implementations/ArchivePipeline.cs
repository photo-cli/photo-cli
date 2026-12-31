using System.IO.Abstractions;

namespace PhotoCli.Archive.Services.Implementations;

public class ArchivePipeline : IArchivePipeline
{
	private const string TargetRelativeFolderProgressName = "Processing target folder";

	private readonly IDirectoryGrouperService _directoryGrouperService;
	private readonly IExifDataAppenderService _exifDataAppenderService;
	private readonly IFileNamerService _fileNamerService;
	private readonly IFileService _fileService;
	private readonly IFileSystem _fileSystem;
	private readonly ILogger<ArchivePipeline> _logger;
	private readonly IArchivePipelineOptions _options;
	private readonly IPhotoCollectorService _photoCollectorService;
	private readonly IReverseGeocodeFetcherService _reverseGeocodeFetcherService;
	private readonly IConsoleWriter _consoleWriter;
	private readonly IDuplicatePhotoRemoveService _duplicatePhotoRemoveService;
	private readonly IDbService _dbService;
	private readonly ArchiveDatabaseOptions _archiveDatabaseOptions;

	public ArchivePipeline(ILogger<ArchivePipeline> logger, IArchivePipelineOptions options, IPhotoCollectorService photoCollectorService, IExifDataAppenderService exifDataAppenderService,
		IDirectoryGrouperService directoryGrouperService, IFileNamerService fileNamerService, IFileService fileService, IFileSystem fileSystem,
		IReverseGeocodeFetcherService reverseGeocodeFetcherService, IConsoleWriter consoleWriter, IDuplicatePhotoRemoveService duplicatePhotoRemoveService,
		ArchiveDatabaseOptions archiveDatabaseOptions, IDbService dbService)
	{
		_logger = logger;
		_options = options;
		_photoCollectorService = photoCollectorService;
		_exifDataAppenderService = exifDataAppenderService;
		_directoryGrouperService = directoryGrouperService;
		_fileNamerService = fileNamerService;
		_fileService = fileService;
		_fileSystem = fileSystem;
		_reverseGeocodeFetcherService = reverseGeocodeFetcherService;
		_consoleWriter = consoleWriter;
		_duplicatePhotoRemoveService = duplicatePhotoRemoveService;
		_archiveDatabaseOptions = archiveDatabaseOptions;
		_dbService = dbService;
	}

	public async Task<ArchivePipelineResult> Run(string sourceFolderPath, CancellationToken cancellationToken = default)
	{
		if (!_fileSystem.Directory.Exists(sourceFolderPath))
		{
			_logger.LogCritical("Input folder path not exists");
			return ArchivePipelineResult.Stopped(ArchivePipelineStatus.InputFolderNotExists);
		}

		var photosFound = _photoCollectorService.Collect(sourceFolderPath, true, true);
		if (photosFound.Count == 0)
		{
			return ArchivePipelineResult.Stopped(ArchivePipelineStatus.NoPhotoFound);
		}

		cancellationToken.ThrowIfCancellationRequested();
		var exifDataResult = _exifDataAppenderService.ExtractExifData(photosFound);
		var photosWithExif = exifDataResult.Photos;

		var preventReason = ExifDataGuard.Check(_logger, exifDataResult, _options.InvalidFileFormatAction == ArchiveInvalidFormatAction.PreventProcess,
			_options.NoPhotoTakenDateAction == ArchiveNoPhotoTakenDateAction.PreventProcess, _options.NoCoordinateAction == ArchiveNoCoordinateAction.PreventProcess,
			_options.ExpectedDayRange);
		if (preventReason != ExifDataPreventReason.None)
		{
			return ArchivePipelineResult.Stopped(StatusOf(preventReason), ExifDataGuard.PhotosOf(preventReason, exifDataResult).Select(photo => photo.PhotoFile.SourcePath).ToList());
		}

		var preventAlbumStatus = await PreventProcessOnAlbumConfiguration(exifDataResult);
		if (preventAlbumStatus != null)
		{
			return ArchivePipelineResult.Stopped(preventAlbumStatus.Value);
		}

		cancellationToken.ThrowIfCancellationRequested();
		var photosHashed = await _fileService.CalculateFileHash(photosWithExif);

		if (_options.ReverseGeocodeProvider != ReverseGeocodeProvider.Disabled)
		{
			cancellationToken.ThrowIfCancellationRequested();
			_reverseGeocodeFetcherService.RateLimitWarning();
			(photosHashed, var allPhotosHasReverseGeocodedAsRequested) = await _reverseGeocodeFetcherService.Fetch(photosHashed, false);
			if (_options.MissingReverseGeocodeAction == MissingReverseGeocodeAction.PreventProcess && !allPhotosHasReverseGeocodedAsRequested)
			{
				return ArchivePipelineResult.Stopped(ArchivePipelineStatus.PhotosWithMissingReverseGeocode);
			}
		}

		var groupedPhotosByRelativeDirectory = _directoryGrouperService.GroupFiles(photosHashed, sourceFolderPath, FolderProcessType.FlattenAllSubFolders,
			GroupByFolderType.YearMonthDay, true, true, false);

		// Nothing was written so far. From here on the run isn't stopped between a folder's copies and their records: the next run would find the files without them.
		cancellationToken.ThrowIfCancellationRequested();
		_consoleWriter.ProgressStart(TargetRelativeFolderProgressName, groupedPhotosByRelativeDirectory.Count);
		var isNotDryRun = !_options.IsDryRun;

		var copiedPhotos = new List<Photo>();
		var photosWithoutRecord = new List<Photo>();
		foreach (var (targetRelativeDirectoryPath, photosInRelativeDirectory) in groupedPhotosByRelativeDirectory)
		{
			_logger.LogTrace("Processing {TargetRelativeDirectory}", targetRelativeDirectoryPath);

			var uniquePhotos = _duplicatePhotoRemoveService.GroupAndFilterByPhotoHash(photosInRelativeDirectory);
			var renamedPhotos = _fileNamerService.SetArchiveFileName(uniquePhotos);
			var newCopiedFiles = _fileService.CopyIfNotExists(renamedPhotos, _archiveDatabaseOptions.Path, _options.IsDryRun);
			if (isNotDryRun)
			{
				var allFilesVerified = await _fileService.VerifyFileIntegrity(uniquePhotos);
				if (!allFilesVerified)
				{
					return ArchivePipelineResult.Stopped(ArchivePipelineStatus.FileVerifyErrors);
				}
			}
			copiedPhotos.AddRange(newCopiedFiles);
			photosWithoutRecord.AddRange(await PhotosInArchiveFolderWithoutRecord(uniquePhotos, newCopiedFiles));
			_consoleWriter.InProgressItemComplete(TargetRelativeFolderProgressName);
			_logger.LogTrace("Processed {TargetRelativeDirectory}", targetRelativeDirectoryPath);
		}
		_consoleWriter.ProgressFinish(TargetRelativeFolderProgressName);

		if (isNotDryRun)
		{
			_consoleWriter.Write("Verified all photo files copied successfully by comparing file hashes from original photo files.");
		}

		var (archived, photoDb) = await _dbService.Archive([.. copiedPhotos, .. photosWithoutRecord], _options.IsDryRun);
		if (!archived)
		{
			return ArchivePipelineResult.Stopped(ArchivePipelineStatus.PhotosNotSaved);
		}

		var albumStatus = await SaveAlbums(photoDb, exifDataResult.DateRange);
		if (albumStatus != ArchivePipelineStatus.Success)
		{
			return new ArchivePipelineResult(albumStatus, photoDb);
		}

		if (_options.DeleteSource)
		{
			// A photo this run copied has a source apart from the archived file. One it found in the archive folder doesn't when the source folder is or holds the archive.
			var photosWithAnotherSource = photosWithoutRecord.Where(photo => _options.IsDryRun || !_fileService.SourceCanBeTarget(photo));
			_fileService.DeletePhotoSources([.. copiedPhotos, .. photosWithAnotherSource], _options.IsDryRun);
		}

		return new ArchivePipelineResult(ArchivePipelineStatus.Success, photoDb);
	}

	private static ArchivePipelineStatus StatusOf(ExifDataPreventReason preventReason) => preventReason switch
	{
		ExifDataPreventReason.InvalidFileFormat => ArchivePipelineStatus.PhotosWithInvalidFileFormat,
		ExifDataPreventReason.NoCoordinateAndNoDate => ArchivePipelineStatus.PhotosWithNoCoordinateAndNoDate,
		ExifDataPreventReason.NoDate => ArchivePipelineStatus.PhotosWithNoDate,
		ExifDataPreventReason.NoCoordinate => ArchivePipelineStatus.PhotosWithNoCoordinate,
		ExifDataPreventReason.UnexpectedDateRange => ArchivePipelineStatus.PhotosWithUnexpectedDateRange,
		_ => throw new PhotoCliException($"Not defined prevent reason on {nameof(StatusOf)}: {preventReason}"),
	};

	/// <summary>
	/// The photos whose file was already in the archive folder, but which the archive database has no record of: a run that stopped between copying the files and
	/// saving them (a file that failed its verification, an interrupted process) left them. They are archived with the copied photos; a photo with a record is skipped
	/// as already archived. The files not copied are the ones that existed: a file that could not be copied fails the verification before, and a dry run copies nothing.
	/// </summary>
	private async Task<IReadOnlyCollection<Photo>> PhotosInArchiveFolderWithoutRecord(IReadOnlyCollection<Photo> photos, IReadOnlyCollection<Photo> copiedPhotos)
	{
		var existedPhotos = photos.Except<Photo>(copiedPhotos, ReferenceEqualityComparer.Instance).Where(photo => photo.PhotoFile.TargetRelativePath != null).ToList();
		// Nothing to look up when no file existed, so the first dry run for an archive folder doesn't create its database.
		if (existedPhotos.Count == 0)
		{
			return [];
		}

		var archivedPaths = await _dbService.GetArchivedPhotoPaths(existedPhotos.Select(photo => photo.PhotoFile.TargetRelativePath!).ToList());
		var photosWithoutRecord = existedPhotos.Where(photo => !archivedPaths.Contains(photo.PhotoFile.TargetRelativePath!)).ToList();
		foreach (var photo in photosWithoutRecord)
		{
			_logger.LogWarning("Photo file is in the archive folder without a record in the archive database, archiving it: {Path}", photo.PhotoFile.TargetRelativePath);
		}
		return photosWithoutRecord;
	}

	private async Task<ArchivePipelineStatus?> PreventProcessOnAlbumConfiguration(ExifDataResult exifDataResult)
	{
		if (_options.AlbumType == null)
		{
			return null;
		}

		if (_options.AlbumType == ArchiveAlbumType.DateRange && exifDataResult.DateRange == null)
		{
			return ArchivePipelineStatus.NoDateRangeFoundOnPhotos;
		}

		if (_options.AlbumNameNew.IsPresent())
		{
			var existingAlbum = await _dbService.GetAlbumByName(_options.AlbumNameNew);
			if (existingAlbum != null)
			{
				return ArchivePipelineStatus.AlbumNameMustBeUnique;
			}
		}
		else if (_options.AlbumIdUpdate != null)
		{
			var existingAlbum = await _dbService.GetAlbumById(_options.AlbumIdUpdate.Value);
			if (existingAlbum == null)
			{
				return ArchivePipelineStatus.AlbumNotFound;
			}
		}
		else
		{
			throw new PhotoCliException($"Not defined album flow on {nameof(PreventProcessOnAlbumConfiguration)} for album type: ${_options.AlbumType}");
		}
		return null;
	}

	private async Task<ArchivePipelineStatus> SaveAlbums(List<PhotoEntity> photos, AlbumDateRange? albumDateRange)
	{
		if (_options.AlbumType != null)
		{
			var status = StatusOf(await SaveUserDefinedAlbums(photos, albumDateRange));
			if (status != ArchivePipelineStatus.Success)
			{
				return status;
			}
		}

		if (_options.AutoReverseGeocodeAlbum)
		{
			var status = StatusOf(await _dbService.SaveReverseGeocodeAlbums(photos, _options.IsDryRun));
			if (status != ArchivePipelineStatus.Success)
			{
				return status;
			}
		}

		return ArchivePipelineStatus.Success;
	}

	private async Task<AlbumResult> SaveUserDefinedAlbums(List<PhotoEntity> photos, AlbumDateRange? albumDateRange)
	{
		if (_options.AlbumNameNew.IsPresent())
		{
			switch (_options.AlbumType)
			{
				case ArchiveAlbumType.Individual:
					return await _dbService.NewIndividualAlbum(_options.AlbumNameNew, photos, _options.IsDryRun);
				case ArchiveAlbumType.DateRange:
					if (albumDateRange == null)
					{
						throw new PhotoCliException($"Creating DateRange album without date range, must be prevented early in the process validated on ${nameof(PreventProcessOnAlbumConfiguration)}");
					}
					return await _dbService.NewDateRangeAlbum(_options.AlbumNameNew, albumDateRange, photos, _options.IsDryRun);
				default:
					throw new PhotoCliException($"Not defined album type: {_options.AlbumType} for new album flow on ${nameof(SaveUserDefinedAlbums)}");
			}
		}

		if (_options.AlbumIdUpdate != null)
		{
			var albumId = _options.AlbumIdUpdate.Value;
			switch (_options.AlbumType)
			{
				case ArchiveAlbumType.Individual:
					return await _dbService.UpdateIndividualAlbum(albumId, photos, _options.IsDryRun);
				case ArchiveAlbumType.DateRange:
					if (albumDateRange == null)
					{
						throw new PhotoCliException($"Updating DateRange album without date range, must be prevented early in the process validated on ${nameof(PreventProcessOnAlbumConfiguration)}");
					}
					return await _dbService.UpdateDateRangeAlbum(albumId, albumDateRange, photos, _options.IsDryRun);
				default:
					throw new PhotoCliException($"Not defined album type: {_options.AlbumType} for album update flow on ${nameof(SaveUserDefinedAlbums)}");
			}
		}

		throw new PhotoCliException($"Not defined album flow on {nameof(SaveUserDefinedAlbums)}");
	}

	private static ArchivePipelineStatus StatusOf(AlbumResult albumResult) => albumResult switch
	{
		AlbumResult.Successful => ArchivePipelineStatus.Success,
		AlbumResult.AlbumExists => ArchivePipelineStatus.AlbumExists,
		AlbumResult.NoPhotosToAddInAlbum => ArchivePipelineStatus.NoPhotosToAddInAlbum,
		AlbumResult.DataInconsistency => ArchivePipelineStatus.AlbumNotSaved,
		AlbumResult.AlbumNotFound => ArchivePipelineStatus.AlbumNotFound,
		AlbumResult.ExistingConfigurationNotInCorrectFormat => ArchivePipelineStatus.ExistingAlbumConfigurationNotValid,
		_ => throw new PhotoCliException($"Not defined album result on {nameof(StatusOf)} for {nameof(AlbumResult)}: {albumResult}"),
	};
}

using System.IO.Abstractions;
using Spectre.Console;

namespace PhotoCli.Runners;

public class CopyRunner : BaseRunner, IConsoleRunner
{
	private const string TargetRelativeFolderProgressName = "Processing target folder";

	private readonly ICsvService _csvService;
	private readonly IDirectoryGrouperService _directoryGrouperService;
	private readonly IExifDataAppenderService _exifDataAppenderService;
	private readonly IExifOrganizerService _exifOrganizerService;
	private readonly IFileNamerService _fileNamerService;
	private readonly IFileService _fileService;
	private readonly IFileSystem _fileSystem;
	private readonly IFolderRenamerService _folderRenamer;
	private readonly ILogger<CopyRunner> _logger;
	private readonly CopyOptions _options;
	private readonly IPhotoCollectorService _photoCollectorService;
	private readonly IReverseGeocodeFetcherService _reverseGeocodeFetcherService;
	private readonly ToolOptions _toolOptions;
	private readonly IConsoleWriter _consoleWriter;
	private readonly Statistics _statistics;

	public CopyRunner(ILogger<CopyRunner> logger, CopyOptions options, IPhotoCollectorService photoCollectorService, IExifDataAppenderService exifDataAppenderService,
		IDirectoryGrouperService directoryGrouperService, IFileNamerService fileNamerService, IFileService fileService, IFileSystem fileSystem, IExifOrganizerService exifOrganizerService,
		IFolderRenamerService folderRenamer, IReverseGeocodeFetcherService reverseGeocodeFetcherService, ICsvService csvService, ToolOptions toolOptions, Statistics statistics,
		IConsoleWriter consoleWriter) : base(logger, fileSystem, statistics, consoleWriter)
	{
		_options = options;
		_logger = logger;
		_photoCollectorService = photoCollectorService;
		_exifDataAppenderService = exifDataAppenderService;
		_directoryGrouperService = directoryGrouperService;
		_fileNamerService = fileNamerService;
		_fileService = fileService;
		_fileSystem = fileSystem;
		_exifOrganizerService = exifOrganizerService;
		_folderRenamer = folderRenamer;
		_reverseGeocodeFetcherService = reverseGeocodeFetcherService;
		_csvService = csvService;
		_toolOptions = toolOptions;
		_consoleWriter = consoleWriter;
		_statistics = statistics;
	}

	public async Task<ExitCode> Execute()
	{
		var sourceFolderPath = _options.InputPath ?? Environment.CurrentDirectory;

		if (!CheckInputFolderExists(sourceFolderPath, out var exitCodeInputFolder))
			return exitCodeInputFolder;

		if (!CheckOutputPathIsUsing(_options.IsDryRun, out var exitCodeOutputPath))
			return exitCodeOutputPath;

		var processAllSubFolders = _options.FolderProcessType != FolderProcessType.Single;
		var photosFound = _photoCollectorService.Collect(sourceFolderPath, processAllSubFolders, true);
		if (photosFound.Count == 0)
		{
			Console.WriteLine($"No photo found on folder: {sourceFolderPath}");
			return ExitCode.NoPhotoFoundOnDirectory;
		}

		var isInvalidFileFormatPreventProcessOptionSelected = _options.InvalidFileFormatAction == CopyInvalidFormatAction.PreventProcess;
		var isNoPhotoTakenDatePreventProcessOptionSelected = _options.NoPhotoTakenDateAction == CopyNoPhotoTakenDateAction.PreventProcess;
		var isNoCoordinatePreventProcessOptionSelected = _options.NoCoordinateAction == CopyNoCoordinateAction.PreventProcess;

		var exifDataResult = _exifDataAppenderService.ExtractExifData(photosFound);

		var photosWithExif = exifDataResult.Photos;
		if (!ExifDataPreventActions(out var exitCodeNoExif, exifDataResult,
				isInvalidFileFormatPreventProcessOptionSelected, isNoPhotoTakenDatePreventProcessOptionSelected, isNoCoordinatePreventProcessOptionSelected, _options.ExpectedDayRange))
		{
			return exitCodeNoExif;
		}

		if (_options.ReverseGeocodeProvider != ReverseGeocodeProvider.Disabled)
		{
			_reverseGeocodeFetcherService.RateLimitWarning();
			(photosWithExif, var allPhotosHasReverseGeocodedAsRequested) = await _reverseGeocodeFetcherService.Fetch(photosWithExif, true);
			if (_options.MissingReverseGeocodeAction == MissingReverseGeocodeAction.PreventProcess && !allPhotosHasReverseGeocodedAsRequested)
				return ExitCode.PhotosWithMissingReverseGeocodeInfoAsRequested;
		}

		var invalidFileFormatGroupedInSubFolder = _options.InvalidFileFormatAction == CopyInvalidFormatAction.InSubFolder;
		var noPhotoDateTimeTakenGroupedInSubFolder = _options.NoPhotoTakenDateAction == CopyNoPhotoTakenDateAction.InSubFolder;
		var noReverseGeocodeGroupedInSubFolder = _options.NoCoordinateAction == CopyNoCoordinateAction.InSubFolder;

		var groupedPhotosByRelativeDirectory = _directoryGrouperService.GroupFiles(photosWithExif, sourceFolderPath, _options.FolderProcessType, _options.GroupByFolderType,
			invalidFileFormatGroupedInSubFolder, noPhotoDateTimeTakenGroupedInSubFolder, noReverseGeocodeGroupedInSubFolder);

		var filteredPhotosByRelativeDirectory = new Dictionary<string, IReadOnlyCollection<Photo>>();

		_consoleWriter.ProgressStart(TargetRelativeFolderProgressName, groupedPhotosByRelativeDirectory.Count);
		var verifyFileIntegrity = _options is { Verify: true, IsDryRun: false };
		foreach (var (targetRelativeDirectoryPath, photos) in groupedPhotosByRelativeDirectory)
		{
			_logger.LogTrace("Processing {TargetRelativeDirectory}", targetRelativeDirectoryPath);

			var (filteredAndOrderedPhotos, keptPhotosNotInFilter) = _exifOrganizerService.FilterAndSortByNoActionTypes(photos,
				_options.InvalidFileFormatAction, _options.NoPhotoTakenDateAction, _options.NoCoordinateAction, targetRelativeDirectoryPath);

			var renamedPhotos = _fileNamerService.SetFileName(filteredAndOrderedPhotos, _options.NamingStyle, _options.NumberNamingTextStyle);

			if (_options.FolderProcessType is FolderProcessType.SubFoldersPreserveFolderHierarchy && _options is { FolderAppendType: not null, FolderAppendLocationType: not null })
				renamedPhotos = _folderRenamer.RenameByFolderAppendType(renamedPhotos, _options.FolderAppendType.Value, _options.FolderAppendLocationType.Value, targetRelativeDirectoryPath);

			var allPhotos = new List<Photo>(renamedPhotos);
			allPhotos.AddRange(keptPhotosNotInFilter);

			var copiedPhotos = _fileService.Copy(allPhotos, _options.OutputPath, _options.IsDryRun);

			filteredPhotosByRelativeDirectory.Add(targetRelativeDirectoryPath, copiedPhotos);
			if (verifyFileIntegrity)
			{
				var allFilesVerified = await _fileService.VerifyFileIntegrity(copiedPhotos);
				if (!allFilesVerified)
					return ExitCode.FileVerifyErrors;
			}

			var processingFolderInfo = targetRelativeDirectoryPath == "" ? "root" : targetRelativeDirectoryPath;
			_consoleWriter.InProgressItemComplete(TargetRelativeFolderProgressName, processingFolderInfo);
			_logger.LogTrace("Processed {TargetRelativeDirectory}", targetRelativeDirectoryPath);
		}
		_consoleWriter.ProgressFinish(TargetRelativeFolderProgressName);
		var filteredAllPhotos = filteredPhotosByRelativeDirectory.SelectMany(s => s.Value).ToList();

		if (verifyFileIntegrity)
		{
			await _fileService.SaveGnuHashFileTree(filteredAllPhotos, _options.OutputPath);
			_consoleWriter.WriteSuccess("Verified all photo files copied successfully by comparing file hashes from original photo files.");
			_consoleWriter.WriteSuccess($"All files SHA1 hashes written into file: {Constants.VerifyFileHashFileName}. You may also verify yourself with `sha1sum --check {Constants.VerifyFileHashFileName}` tool in Linux/macOS.");
		}

		await _csvService.CreateCopyReport(filteredAllPhotos, _options.OutputPath, _options.IsDryRun);
		WriteStatistics();
		// The photos that couldn't be copied are left out of the output, the report and the verification: the run must not end as a success.
		if (_statistics.FileIoErrors.Count > 0)
		{
			_logger.LogCritical("{FileIoErrorCount} photo(s) couldn't be copied, see the file IO errors", _statistics.FileIoErrors.Count);
			return ExitCode.FileCopyErrors;
		}
		_consoleWriter.WriteSuccess("Copy process completed successfully");
		return ExitCode.Success;
	}

	private bool CheckOutputPathIsUsing(bool isDryRun, out ExitCode exitCode)
	{
		if (isDryRun)
		{
			var outputFile = _fileSystem.FileInfo.New(_toolOptions.DryRunCsvReportFileName);
			if (outputFile.Exists)
			{
				_logger.LogCritical("Output file: {Path} is exists", _toolOptions.DryRunCsvReportFileName);
				exitCode = ExitCode.OutputPathIsExists;
				return false;
			}

			exitCode = ExitCode.Unset;
			return true;
		}

		var outputDirectory = _fileSystem.DirectoryInfo.New(_options.OutputPath);
		if (!outputDirectory.Exists)
		{
			if (!HasCreatedDirectory(outputDirectory))
			{
				exitCode = ExitCode.OutputPathDontHaveCreateDirectoryPermission;
				return false;
			}
		}
		else
		{
			var subDirectoryCount = outputDirectory.GetDirectories().Length;
			var fileCount = outputDirectory.GetFiles().Length;
			if (subDirectoryCount > 0 || fileCount > 0)
			{
				_logger.LogCritical("Output folder: {Path} is not empty. It has {SubDirectoryCount} directory, {FileCount} files in it", _options.OutputPath, subDirectoryCount, fileCount);
				exitCode = ExitCode.OutputFolderIsNotEmpty;
				return false;
			}
		}

		exitCode = ExitCode.Unset;
		return true;
	}
}

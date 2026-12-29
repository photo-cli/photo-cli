using System.IO.Abstractions;

namespace PhotoCli.Runners;

/// <summary>
/// The archive verb: runs <see cref="IArchivePipeline"/> on the input folder and reports its result on the console and as the exit code.
/// </summary>
public class ArchiveRunner : BaseRunner, IConsoleRunner
{
	private readonly IArchivePipeline _archivePipeline;
	private readonly ArchiveOptions _options;
	private readonly IConsoleWriter _consoleWriter;

	public ArchiveRunner(ILogger<ArchiveRunner> logger, ArchiveOptions options, IArchivePipeline archivePipeline, IFileSystem fileSystem, Statistics statistics, IConsoleWriter consoleWriter)
		: base(logger, fileSystem, statistics, consoleWriter)
	{
		_options = options;
		_archivePipeline = archivePipeline;
		_consoleWriter = consoleWriter;
	}

	public async Task<ExitCode> Execute()
	{
		var sourceFolderPath = _options.InputPath ?? Environment.CurrentDirectory;

		var result = await _archivePipeline.Run(sourceFolderPath);
		if (result.Status == ArchivePipelineStatus.NoPhotoFound)
		{
			Console.WriteLine($"No photo found on folder: {sourceFolderPath}");
		}

		var exitCode = ExitCodeOf(result.Status);
		if (exitCode != ExitCode.Success)
		{
			return exitCode;
		}

		WriteStatistics();
		_consoleWriter.WriteSuccess("Archive process completed successfully");
		return ExitCode.Success;
	}

	internal static ExitCode ExitCodeOf(ArchivePipelineStatus status) => status switch
	{
		ArchivePipelineStatus.Success => ExitCode.Success,
		ArchivePipelineStatus.InputFolderNotExists => ExitCode.InputFolderNotExists,
		ArchivePipelineStatus.NoPhotoFound => ExitCode.NoPhotoFoundOnDirectory,
		ArchivePipelineStatus.PhotosWithInvalidFileFormat => ExitCode.PhotosWithInvalidFileFormatPreventedProcess,
		ArchivePipelineStatus.PhotosWithNoCoordinateAndNoDate => ExitCode.PhotosWithNoCoordinateAndNoDatePreventedProcess,
		ArchivePipelineStatus.PhotosWithNoDate => ExitCode.PhotosWithNoDatePreventedProcess,
		ArchivePipelineStatus.PhotosWithNoCoordinate => ExitCode.PhotosWithNoCoordinatePreventedProcess,
		ArchivePipelineStatus.PhotosWithUnexpectedDateRange => ExitCode.PhotosWithUnexpectedDateRangePreventedProcess,
		ArchivePipelineStatus.NoDateRangeFoundOnPhotos => ExitCode.NoDataRangeFoundOnPhotos,
		ArchivePipelineStatus.AlbumNameMustBeUnique => ExitCode.AlbumNameMustBeUniqueWhileAddingOrUseUpdate,
		ArchivePipelineStatus.AlbumNotFound => ExitCode.AlbumNotFoundById,
		ArchivePipelineStatus.PhotosWithMissingReverseGeocode => ExitCode.PhotosWithMissingReverseGeocodeInfoAsRequested,
		ArchivePipelineStatus.FileVerifyErrors => ExitCode.FileVerifyErrors,
		ArchivePipelineStatus.PhotosNotSaved => ExitCode.InconsistencyOnSavingPhotosToDatabase,
		ArchivePipelineStatus.AlbumExists => ExitCode.AlbumExist,
		ArchivePipelineStatus.NoPhotosToAddInAlbum => ExitCode.NoPhotosToAddInAlbum,
		ArchivePipelineStatus.AlbumNotSaved => ExitCode.InconsistencyOnSavingUserDefinedAlbumToDatabase,
		ArchivePipelineStatus.ExistingAlbumConfigurationNotValid => ExitCode.ExistingAlbumConfigurationNotValid,
		_ => throw new PhotoCliException($"Not defined archive pipeline status on {nameof(ExitCodeOf)}: {status}"),
	};
}

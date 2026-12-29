namespace PhotoCli.Archive.Services.Contracts;

/// <summary>
/// The archive verb without its console: collects the photos of a folder, reads their EXIF data, hashes and reverse geocodes them, copies them into the archive
/// folder by taken date, verifies the copies, and saves them and their albums to the archive database. Counts are in <see cref="Statistics"/>.
/// </summary>
public interface IArchivePipeline
{
	/// <param name="sourceFolderPath">Folder with the photos to archive, searched with its sub folders.</param>
	/// <param name="cancellationToken">Stops the run between two steps until it copies the first file; ignored after that, so no file is left without a record.</param>
	Task<ArchivePipelineResult> Run(string sourceFolderPath, CancellationToken cancellationToken = default);
}

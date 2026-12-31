namespace PhotoCli.Archive.Services.Contracts;

public interface IFileService
{
	IReadOnlyCollection<Photo> Copy(IReadOnlyCollection<Photo> photos, string outputFolder, bool isDryRun);
	IReadOnlyCollection<Photo> CopyIfNotExists(IReadOnlyCollection<Photo> photos, string outputFolder, bool isDryRun);
	Task<bool> VerifyFileIntegrity(IEnumerable<Photo> photos);
	Task SaveGnuHashFileTree(IEnumerable<Photo> photos, string outputFolder);
	Task<IReadOnlyCollection<Photo>> CalculateFileHash(IReadOnlyCollection<Photo> photos);
	void CreateOutputFolderIfNotExists(string outputFolder);

	/// <summary>
	/// Whether the source of a photo that was found in the archive folder can be the archived file itself, so that deleting it would delete the only copy: its folder
	/// is the folder of the target, or the target is a link. The same folder can have two paths (over a symbolic link, or mounted twice, as in a container), so a file
	/// created in the target folder is looked for in the source folder. True when that isn't possible.
	/// </summary>
	bool SourceCanBeTarget(Photo photo);

	void DeletePhotoSources(IReadOnlyCollection<Photo> photos, bool isDryRun = false);
	void CreateParentFolderIfNotExist(string filePath);
}

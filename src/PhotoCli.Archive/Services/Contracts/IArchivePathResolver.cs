namespace PhotoCli.Archive.Services.Contracts;

public interface IArchivePathResolver
{
	/// <summary>
	/// False when no archive folder is configured, then <see cref="Resolve"/> always returns null.
	/// </summary>
	bool HasArchiveRoot { get; }

	/// <summary>
	/// Resolves a path relative to the archive folder to a full path, or null when it is rooted or would point outside the archive folder.
	/// </summary>
	string? Resolve(string relativePath);
}

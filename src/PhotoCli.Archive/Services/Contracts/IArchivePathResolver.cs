namespace PhotoCli.Archive.Services.Contracts;

public interface IArchivePathResolver
{
	/// <summary>
	/// False when no archive folder is configured, then <see cref="Resolve"/> always returns null.
	/// </summary>
	bool HasArchiveRoot { get; }

	/// <summary>
	/// Resolves a path relative to the archive folder to a full path, or null when it is rooted, isn't a valid path, or would point outside the archive folder or at
	/// the folder itself. Backslashes are separators on every operating system, as an archive created on Windows stores them.
	/// </summary>
	string? Resolve(string relativePath);
}

using System.IO.Abstractions;

namespace PhotoCli.Archive.Services.Implementations;

public class ArchivePathResolver : IArchivePathResolver
{
	private readonly IFileSystem _fileSystem;
	private readonly string? _archiveRoot;
	private readonly char[] _invalidPathChars;

	public ArchivePathResolver(IFileSystem fileSystem, ArchiveDatabaseOptions archiveDatabaseOptions)
	{
		_fileSystem = fileSystem;
		_invalidPathChars = fileSystem.Path.GetInvalidPathChars();
		if (archiveDatabaseOptions.Path.IsMissing())
		{
			return;
		}
		var root = fileSystem.Path.GetFullPath(archiveDatabaseOptions.Path);
		_archiveRoot = root.EndsWith(fileSystem.Path.DirectorySeparatorChar) ? root : root + fileSystem.Path.DirectorySeparatorChar;
	}

	public bool HasArchiveRoot => _archiveRoot != null;

	public string? Resolve(string relativePath)
	{
		// A path with an invalid character (NUL) names no file, and GetFullPath throws for it.
		if (_archiveRoot == null || relativePath.IsMissing() || relativePath.IndexOfAny(_invalidPathChars) >= 0)
		{
			return null;
		}

		// An archive created on Windows stores its paths with backslashes. They are separators on every platform. A file name holding a backslash, which only an
		// unusual setting creates on macOS or Linux (a separator, folder name or date format with '\'), resolves to nested folders and isn't found: an accepted
		// limitation, the settings don't refuse the character.
		var normalizedPath = relativePath.Replace('\\', _fileSystem.Path.DirectorySeparatorChar);
		if (_fileSystem.Path.IsPathRooted(normalizedPath))
		{
			return null;
		}

		var fullPath = _fileSystem.Path.GetFullPath(_fileSystem.Path.Combine(_archiveRoot, normalizedPath));
		// Strictly inside the archive folder: not outside of it (.., a sibling folder starting with the same name), and not the folder itself.
		return fullPath.Length > _archiveRoot.Length && fullPath.StartsWith(_archiveRoot, StringComparison.Ordinal) ? fullPath : null;
	}
}

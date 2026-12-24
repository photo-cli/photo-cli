using System.IO.Abstractions;

namespace PhotoCli.Archive.Services.Implementations;

public class ArchivePathResolver : IArchivePathResolver
{
	private readonly IFileSystem _fileSystem;
	private readonly string? _archiveRoot;

	public ArchivePathResolver(IFileSystem fileSystem, ArchiveDatabaseOptions archiveDatabaseOptions)
	{
		_fileSystem = fileSystem;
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
		if (_archiveRoot == null || relativePath.IsMissing())
		{
			return null;
		}

		// An archive created on Windows stores its paths with backslashes. They are separators on every platform: archived file names never contain one.
		var normalizedPath = relativePath.Replace('\\', _fileSystem.Path.DirectorySeparatorChar);
		if (_fileSystem.Path.IsPathRooted(normalizedPath))
		{
			return null;
		}

		var fullPath = _fileSystem.Path.GetFullPath(_fileSystem.Path.Combine(_archiveRoot, normalizedPath));
		return fullPath.StartsWith(_archiveRoot, StringComparison.Ordinal) ? fullPath : null;
	}
}

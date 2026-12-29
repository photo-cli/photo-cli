namespace PhotoCli.Archive.Services.Implementations;

public class ArchiveIsqLiteConnectionStringProvider : ISQLiteConnectionStringProvider
{
	private readonly ArchiveDatabaseOptions _archiveDatabaseOptions;

	public ArchiveIsqLiteConnectionStringProvider(ArchiveDatabaseOptions options)
	{
		_archiveDatabaseOptions = options;
	}

	/// <summary>
	/// Read-write connection string, built by the archive library so every reader and writer quotes the path the same way.
	/// </summary>
	public string Value => ServiceCollectionExtensions.ArchiveConnectionString(_archiveDatabaseOptions, false);
}

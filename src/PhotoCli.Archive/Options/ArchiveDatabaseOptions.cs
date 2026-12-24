namespace PhotoCli.Archive.Options;

/// <summary>
/// Location of an archive: the archive folder that photo paths are relative to, and optionally a database file outside of it.
/// </summary>
public record ArchiveDatabaseOptions(string Path, string? CustomDatabasePath = null)
{
	/// <summary>
	/// The SQLite database file: <see cref="CustomDatabasePath"/> when set, otherwise <see cref="Constants.ArchiveSQLiteDatabaseFileName"/> inside the archive folder.
	/// </summary>
	public string DatabaseFilePath => CustomDatabasePath ?? System.IO.Path.Combine(Path, Constants.ArchiveSQLiteDatabaseFileName);
}

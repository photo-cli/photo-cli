namespace PhotoCli.Options;

/// <summary>
/// Resolves the archive location of each verb from its command line options, falling back to the saved settings.
/// </summary>
public static class ArchiveDatabaseOptionsFactory
{
	public static ArchiveDatabaseOptions FromArchive(ArchiveOptions options, ToolOptionsRaw raw)
	{
		return new ArchiveDatabaseOptions(options.OutputPath.IsPresent() ? options.OutputPath : raw.ArchivePath ?? string.Empty,
			options.CustomDatabasePath ?? raw.ArchiveDatabasePath);
	}

	public static ArchiveDatabaseOptions FromList(ListOptions options, ToolOptionsRaw raw)
	{
		return new ArchiveDatabaseOptions(options.ArchivePath ?? raw.ArchivePath ?? Environment.CurrentDirectory,
			options.CustomDatabasePath ?? raw.ArchiveDatabasePath);
	}

	public static ArchiveDatabaseOptions FromMcp(McpOptions options, ToolOptionsRaw raw)
	{
		return new ArchiveDatabaseOptions(options.ArchivePath ?? raw.ArchivePath ?? Environment.CurrentDirectory,
			options.CustomDatabasePath ?? raw.ArchiveDatabasePath);
	}
}

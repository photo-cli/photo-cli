using System.IO.Abstractions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Utils;

/// <summary>
/// Checks run before the `mcp` server starts. Standard output is the MCP channel, so every message goes to the error writer (standard error).
/// </summary>
public static class McpServerStartup
{
	/// <summary>
	/// Validates the settings the server uses (the viewer command of the open tools and others).
	/// </summary>
	/// <returns><see cref="ExitCode.AppSettingsInvalidFile"/> after writing the errors, null when the settings are valid.</returns>
	public static ExitCode? ValidateToolOptions(ToolOptions toolOptions, IValidator<ToolOptions> validator, IFileSystem fileSystem, TextWriter error)
	{
		var validationResult = validator.Validate(toolOptions);
		if (validationResult.IsValid)
		{
			return null;
		}

		error.WriteLine($"{AppSettingsLocation.SettingsFilePath(fileSystem)} has some invalid settings. "
			+ $"Undo or reset all settings via `{OptionNames.ApplicationAlias} {OptionNames.SettingsVerb} --{OptionNames.ResetOptionNameLong}`");
		foreach (var validationFailure in validationResult.Errors)
		{
			error.WriteLine(validationFailure.ToString());
		}
		return ExitCode.AppSettingsInvalidFile;
	}

	/// <summary>
	/// Checks that the archive database exists and has the schema this version reads. The server opens it read-only, so it never creates or migrates a database.
	/// </summary>
	/// <returns>
	/// The exit code when the server can't serve the database, after writing why; otherwise null and whether to open the database immutable
	/// (a WAL database in a folder the process can't write to, or on a network share that can't lock it, see <see cref="ServiceCollectionExtensions.ArchiveConnectionString"/>).
	/// </returns>
	public static async Task<(ExitCode? ExitCode, bool Immutable)> CheckArchiveDatabase(ArchiveDatabaseOptions archiveDatabaseOptions, IFileSystem fileSystem, TextWriter error,
		CancellationToken cancellationToken = default)
	{
		var databaseFilePath = fileSystem.Path.GetFullPath(archiveDatabaseOptions.DatabaseFilePath);
		if (!fileSystem.File.Exists(databaseFilePath))
		{
			error.WriteLine($"Archive database not found: {databaseFilePath}. Pass the archive folder with --{OptionNames.ArchivePathOptionNameLong} "
				+ $"or the database file with --{OptionNames.CustomDatabasePathLong}.");
			return (ExitCode.NoArchiveDatabaseFound, false);
		}

		var immutable = false;
		var checkResult = await CheckSchema(archiveDatabaseOptions, false, cancellationToken);
		if (checkResult.Status == ArchiveSchemaStatus.DatabaseNotFound)
		{
			// The file exists, so SQLite most likely can't create the -shm file of the WAL database next to it (read-only folder or mount), or the file system can't
			// lock the database or its -shm file (a network share over SMB or NFS). Opened immutable, SQLite needs neither.
			immutable = true;
			checkResult = await CheckSchema(archiveDatabaseOptions, true, cancellationToken);
		}

		if (!checkResult.IsCompatible)
		{
			error.WriteLine($"{checkResult.Message} ({databaseFilePath})");
			return (checkResult.Status == ArchiveSchemaStatus.DatabaseNotFound ? ExitCode.NoArchiveDatabaseFound : ExitCode.ArchiveDatabaseIncompatible, immutable);
		}

		return (null, immutable);
	}

	private static async Task<ArchiveSchemaCheckResult> CheckSchema(ArchiveDatabaseOptions archiveDatabaseOptions, bool immutable, CancellationToken cancellationToken)
	{
		var connectionString = ServiceCollectionExtensions.ArchiveConnectionString(archiveDatabaseOptions, true, immutable);
		var dbContextOptions = new DbContextOptionsBuilder<ArchiveDbContext>().UseSqlite(connectionString).Options;
		await using var context = new ArchiveDbContext(dbContextOptions);
		return await ArchiveSchema.Check(context, cancellationToken);
	}
}

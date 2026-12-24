using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Archive.Models;

/// <summary>
/// Version contract of the archive database. Applications that only read an archive (without migrating it) check it before querying,
/// so a database written by a newer photo-cli isn't misread.
/// </summary>
public static class ArchiveSchema
{
	/// <summary>
	/// The latest EF Core migration of <see cref="ArchiveDbContext"/> that this version of PhotoCli.Archive knows.
	/// </summary>
	public const string LatestMigrationId = "20250227215321_album-reverse-geocode-cache";

	private const string HistoryTableName = "__EFMigrationsHistory";

	/// <summary>
	/// Reads <c>__EFMigrationsHistory</c> of the archive database and compares it with the migrations this version of PhotoCli.Archive knows.
	/// Doesn't write to the database, so it works with a read-only connection. A database that can't be opened or read is a status, not an exception;
	/// only a canceled <paramref name="cancellationToken"/> throws.
	/// </summary>
	public static async Task<ArchiveSchemaCheckResult> Check(ArchiveDbContext context, CancellationToken cancellationToken = default)
	{
		var knownMigrationIds = context.Database.GetMigrations().ToList();
		List<string> appliedMigrationIds;
		try
		{
			if (!await HistoryTableExists(context, cancellationToken))
			{
				return new ArchiveSchemaCheckResult(ArchiveSchemaStatus.NotAnArchive, null, [], knownMigrationIds);
			}
			appliedMigrationIds = await context.Database
				.SqlQueryRaw<string>($"SELECT \"MigrationId\" AS \"Value\" FROM \"{HistoryTableName}\" ORDER BY \"MigrationId\"")
				.ToListAsync(cancellationToken);
		}
		// SQLITE_READONLY: a WAL database opened read-only in a folder where the -shm file can't be created; open it immutable instead.
		catch (SqliteException ex) when (ex.SqliteErrorCode is 14 /* SQLITE_CANTOPEN */ or 8 /* SQLITE_READONLY */)
		{
			return new ArchiveSchemaCheckResult(ArchiveSchemaStatus.DatabaseNotFound, null, [], knownMigrationIds);
		}
		catch (SqliteException ex) when (ex.SqliteErrorCode is 26 /* SQLITE_NOTADB */)
		{
			return new ArchiveSchemaCheckResult(ArchiveSchemaStatus.NotAnArchive, null, [], knownMigrationIds);
		}
		// Any other SQLite error: damaged pages (SQLITE_CORRUPT), a truncated copy or another I/O error (SQLITE_IOERR) and others. The check reports it instead of
		// throwing, so a damaged archive is a status for the caller (an application starting up, a setup form) rather than an exception.
		catch (SqliteException)
		{
			return new ArchiveSchemaCheckResult(ArchiveSchemaStatus.Unreadable, null, [], knownMigrationIds);
		}

		return Compare(knownMigrationIds, appliedMigrationIds);
	}

	/// <summary>
	/// Compares the migrations applied on a database with the known ones: unknown applied migrations mean the database is newer, missing known ones mean it's older.
	/// </summary>
	public static ArchiveSchemaCheckResult Compare(IReadOnlyCollection<string> knownMigrationIds, IReadOnlyCollection<string> appliedMigrationIds)
	{
		var latestApplied = appliedMigrationIds.Order(StringComparer.Ordinal).LastOrDefault();
		if (appliedMigrationIds.Count == 0)
		{
			return new ArchiveSchemaCheckResult(ArchiveSchemaStatus.NotAnArchive, null, [], knownMigrationIds.ToList());
		}

		var unknown = appliedMigrationIds.Except(knownMigrationIds, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
		var pending = knownMigrationIds.Except(appliedMigrationIds, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
		var status = unknown.Count > 0
			? ArchiveSchemaStatus.NewerThanSupported
			: pending.Count > 0
				? ArchiveSchemaStatus.OlderThanSupported
				: ArchiveSchemaStatus.Compatible;
		return new ArchiveSchemaCheckResult(status, latestApplied, unknown, pending);
	}

	private static async Task<bool> HistoryTableExists(ArchiveDbContext context, CancellationToken cancellationToken)
	{
		var count = await context.Database
			.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = '{HistoryTableName}'")
			.SingleAsync(cancellationToken);
		return count > 0;
	}
}

public enum ArchiveSchemaStatus
{
	/// <summary>The database has exactly the migrations this version knows.</summary>
	Compatible,

	/// <summary>The database file doesn't exist or can't be opened.</summary>
	DatabaseNotFound,

	/// <summary>The file isn't a SQLite database, or has no photo-cli migration history.</summary>
	NotAnArchive,

	/// <summary>The database misses migrations this version knows. photo-cli upgrades it on its next archive run.</summary>
	OlderThanSupported,

	/// <summary>The database has migrations this version doesn't know: it was written by a newer photo-cli.</summary>
	NewerThanSupported,

	/// <summary>The file is a SQLite database that can't be read: damaged pages, a truncated copy, an I/O error.</summary>
	Unreadable,
}

/// <param name="Status">Outcome of the check.</param>
/// <param name="LatestAppliedMigrationId">Latest migration applied on the database, null when there is none.</param>
/// <param name="UnknownMigrationIds">Migrations applied on the database that this version doesn't know.</param>
/// <param name="PendingMigrationIds">Migrations this version knows that aren't applied on the database.</param>
public record ArchiveSchemaCheckResult(ArchiveSchemaStatus Status, string? LatestAppliedMigrationId, IReadOnlyList<string> UnknownMigrationIds, IReadOnlyList<string> PendingMigrationIds)
{
	public bool IsCompatible => Status == ArchiveSchemaStatus.Compatible;

	public string Message => Status switch
	{
		ArchiveSchemaStatus.Compatible => $"Archive database schema is compatible ({LatestAppliedMigrationId}).",
		ArchiveSchemaStatus.DatabaseNotFound => "Archive database file is not found or can't be opened (in a read-only folder, open it immutable).",
		ArchiveSchemaStatus.NotAnArchive => "The file is not a photo-cli archive database.",
		ArchiveSchemaStatus.OlderThanSupported =>
			$"Archive database was created by an older photo-cli version ({LatestAppliedMigrationId ?? "none"}). Run `photo-cli archive` with the current photo-cli version to upgrade it.",
		ArchiveSchemaStatus.NewerThanSupported =>
			$"Archive database was created by a newer photo-cli version ({string.Join(", ", UnknownMigrationIds)}). Update this application to read it.",
		ArchiveSchemaStatus.Unreadable => "Archive database file can't be read, it may be damaged (for example by an interrupted copy or sync): restore it from a backup.",
		_ => Status.ToString(),
	};
}

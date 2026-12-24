using System.IO.Abstractions;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PhotoCli.Archive.Utils.Extensions;

public static class ServiceCollectionExtensions
{
	/// <summary>
	/// Registers the services needed to query an existing archive database and render its photos: <see cref="IDbService"/>, <see cref="IPhotoImageService"/> and
	/// <see cref="IArchivePathResolver"/>, which is what <see cref="McpTools.ArchiveQueryMcpTools"/> needs.
	/// </summary>
	/// <param name="services">Service collection.</param>
	/// <param name="archiveDatabaseOptions">Archive folder and database file.</param>
	/// <param name="readOnly">
	/// Opens the SQLite database read-only, so the archive can't be modified (and a missing database file isn't created). Its queries don't track the entities they
	/// read, as nothing is saved.
	/// </param>
	/// <param name="toolOptions">photo-cli settings, defaults when null.</param>
	/// <param name="immutable">Only with <paramref name="readOnly"/>: see <see cref="ArchiveConnectionString"/>.</param>
	public static IServiceCollection AddArchiveReadServices(this IServiceCollection services, ArchiveDatabaseOptions archiveDatabaseOptions, bool readOnly, ToolOptions? toolOptions = null,
		bool immutable = false)
	{
		var connectionString = ArchiveConnectionString(archiveDatabaseOptions, readOnly, immutable);
		services.AddDbContext<ArchiveDbContext>(o =>
		{
			o.UseSqlite(connectionString);
			if (readOnly)
			{
				o.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
			}
		});
		services.AddScoped<IArchiveDbContextProvider, McpArchiveDbContextProvider>();
		services.AddSingleton(archiveDatabaseOptions);
		services.TryAddSingleton(toolOptions ?? ToolOptions.Default());
		services.TryAddSingleton(new Statistics());
		services.TryAddSingleton<IConsoleWriter, NullConsoleWriter>();
		services.TryAddSingleton<IFileSystem, FileSystem>();
		services.AddSingleton<IArchivePathResolver, ArchivePathResolver>();
		services.AddScoped<IDbService, DbService>();
		services.AddSingleton<IPhotoImageService, PhotoImageService>();
		return services;
	}

	/// <summary>
	/// Registers the services that act on the machine running the server, needed by <see cref="McpTools.ArchiveLocalMcpTools"/>.
	/// Only for local transports (stdio): a remote client must never be able to start processes on the host.
	/// </summary>
	public static IServiceCollection AddArchiveLocalServices(this IServiceCollection services)
	{
		services.AddSingleton<IProcessLauncher, ProcessLauncher>();
		return services;
	}

	/// <summary>
	/// Connection string of the archive database.
	/// </summary>
	/// <param name="archiveDatabaseOptions">Archive folder and database file.</param>
	/// <param name="readOnly">Opens the database read-only.</param>
	/// <param name="immutable">
	/// Only with <paramref name="readOnly"/>: opens the database with SQLite's immutable flag, without locks or a WAL index. Archives are in WAL mode, and SQLite
	/// can't open a WAL database read-only when it can't create the -shm file next to it: use this for archives in folders the process can't write to
	/// (read-only mounts). SQLite then doesn't notice changes made while connections are open; reopen them (<see cref="SqliteConnection.ClearAllPools"/>) after
	/// the database file changes.
	/// </param>
	public static string ArchiveConnectionString(ArchiveDatabaseOptions archiveDatabaseOptions, bool readOnly, bool immutable = false)
	{
		if (immutable && !readOnly)
		{
			throw new ArgumentException("An immutable connection must be read-only.", nameof(immutable));
		}
		var dataSource = immutable
			? $"{SqliteFileUri(System.IO.Path.GetFullPath(archiveDatabaseOptions.DatabaseFilePath), OperatingSystem.IsWindows())}?immutable=1"
			: archiveDatabaseOptions.DatabaseFilePath;
		var builder = new SqliteConnectionStringBuilder { DataSource = dataSource };
		if (readOnly)
		{
			builder.Mode = SqliteOpenMode.ReadOnly;
		}
		return builder.ToString();
	}

	/// <summary>
	/// SQLite URI filename (https://sqlite.org/uri.html) of a full path, every byte but unreserved characters, '/' and ':' percent-encoded.
	/// Built by hand: <see cref="Uri"/> turns a Windows UNC path (\\server\share\db) into an authority (file://server/share/db), which SQLite rejects;
	/// SQLite reads <c>file:////server/share/db</c> as the UNC path.
	/// </summary>
	/// <param name="fullPath">Full path of the file.</param>
	/// <param name="isWindows">Whether <paramref name="fullPath"/> is a Windows path (backslashes, drive letters, UNC).</param>
	internal static string SqliteFileUri(string fullPath, bool isWindows)
	{
		var path = isWindows ? fullPath.Replace('\\', '/') : fullPath;
		if (isWindows && !path.StartsWith('/'))
		{
			// A drive path: C:/photos becomes file:///C:/photos.
			path = "/" + path;
		}

		var uri = new StringBuilder("file://");
		foreach (var b in Encoding.UTF8.GetBytes(path))
		{
			var c = (char)b;
			if (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '/' or ':')
			{
				uri.Append(c);
			}
			else
			{
				uri.Append('%').Append(b.ToString("X2"));
			}
		}
		return uri.ToString();
	}
}

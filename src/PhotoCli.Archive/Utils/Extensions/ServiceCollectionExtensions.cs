using System.IO.Abstractions;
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
	/// <param name="readOnly">Opens the SQLite database read-only, so the archive can't be modified (and a missing database file isn't created).</param>
	/// <param name="toolOptions">photo-cli settings, defaults when null.</param>
	public static IServiceCollection AddArchiveReadServices(this IServiceCollection services, ArchiveDatabaseOptions archiveDatabaseOptions, bool readOnly, ToolOptions? toolOptions = null)
	{
		var connectionString = ArchiveConnectionString(archiveDatabaseOptions, readOnly);
		services.AddDbContext<ArchiveDbContext>(o => o.UseSqlite(connectionString));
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

	public static string ArchiveConnectionString(ArchiveDatabaseOptions archiveDatabaseOptions, bool readOnly)
	{
		var builder = new SqliteConnectionStringBuilder { DataSource = archiveDatabaseOptions.DatabaseFilePath };
		if (readOnly)
		{
			builder.Mode = SqliteOpenMode.ReadOnly;
		}
		return builder.ToString();
	}
}

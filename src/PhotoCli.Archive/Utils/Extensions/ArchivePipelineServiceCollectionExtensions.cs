using System.IO.Abstractions;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace PhotoCli.Archive.Utils.Extensions;

public static class ArchivePipelineServiceCollectionExtensions
{
	/// <summary>
	/// Registers everything <see cref="IArchivePipeline"/> needs to add photos to an archive, creating the archive folder and its database when they don't exist.
	/// For an application that archives photos the way the archive verb does. Use a service provider of its own for every run: the counts in
	/// <see cref="Statistics"/>, the file hashes and the database context are kept for the lifetime of the provider, which closes the database when disposed.
	/// </summary>
	/// <param name="services">Service collection.</param>
	/// <param name="archiveDatabaseOptions">Archive folder and database file.</param>
	/// <param name="options">What to do with the photos.</param>
	/// <param name="apiKeyStore">API keys of the reverse geocode providers, see <see cref="ApiKeyStore.Build"/>.</param>
	/// <param name="userAgent">User agent of the reverse geocode requests: the providers ask for one that names the application.</param>
	/// <param name="toolOptions">photo-cli settings (folder and file name formats, supported extensions), defaults when null.</param>
	/// <remarks>
	/// Register an <see cref="IConsoleWriter"/> before to receive the progress, and logging (<c>AddLogging</c>). Not for a collection that has
	/// <see cref="ServiceCollectionExtensions.AddArchiveReadServices"/>: both register <see cref="IDbService"/>.
	/// </remarks>
	public static IServiceCollection AddArchiveWriteServices(this IServiceCollection services, ArchiveDatabaseOptions archiveDatabaseOptions, IArchivePipelineOptions options,
		ApiKeyStore apiKeyStore, ProductInfoHeaderValue userAgent, ToolOptions? toolOptions = null)
	{
		services.AddSingleton(archiveDatabaseOptions);
		services.AddSingleton(options);
		services.AddSingleton<IReverseGeocodeOptions>(options);
		services.TryAddSingleton(toolOptions ?? ToolOptions.Default());
		services.TryAddSingleton(new Statistics());
		services.TryAddSingleton<IConsoleWriter, NullConsoleWriter>();
		services.TryAddSingleton<IFileSystem, FileSystem>();
		services.AddSingleton<IArchivePathResolver, ArchivePathResolver>();
		services.AddArchiveDatabaseWriteServices();
		services.AddArchivePipelineServices();
		services.AddReverseGeocodeServices(apiKeyStore, userAgent, useDatabaseCache: true);
		return services;
	}

	/// <summary>
	/// Registers the read-write archive database: <see cref="IDbService"/> over one <see cref="ArchiveDbContext"/> for the lifetime of the provider, which creates
	/// the database and applies its migrations on first use. Needs <see cref="ArchiveDatabaseOptions"/>.
	/// </summary>
	public static IServiceCollection AddArchiveDatabaseWriteServices(this IServiceCollection services)
	{
		services.AddSingleton<ISQLiteConnectionStringProvider, ArchiveIsqLiteConnectionStringProvider>();
		services.AddSingleton<IArchiveDbContextProvider, ArchiveDbContextProvider>();
		services.AddTransient<IDbService, DbService>();
		return services;
	}

	/// <summary>
	/// Registers the steps of the archive pipeline and <see cref="IArchivePipeline"/> itself. They need <see cref="ToolOptions"/>, <see cref="Statistics"/>,
	/// <see cref="IConsoleWriter"/> and <see cref="IFileSystem"/>; the pipeline also <see cref="IArchivePipelineOptions"/>, <see cref="ArchiveDatabaseOptions"/>,
	/// <see cref="IDbService"/> and the reverse geocode services (<see cref="AddReverseGeocodeServices"/>).
	/// </summary>
	public static IServiceCollection AddArchivePipelineServices(this IServiceCollection services)
	{
		services.AddTransient<IExifParserService, ExifParserService>();
		services.AddTransient<IExifDataAppenderService, ExifDataAppenderService>();
		services.AddTransient<IPhotoCollectorService, PhotoCollectorService>();
		services.AddTransient<IDirectoryGrouperService, DirectoryGrouperService>();
		services.AddTransient<IFileNamerService, FileNamerService>();
		services.AddTransient<IFileService, FileService>();
		services.AddTransient<ISequentialNumberEnumeratorService, SequentialNumberEnumeratorService>();
		services.AddTransient<IExifDataGrouperService, ExifDataGrouperService>();
		services.AddTransient<IDuplicatePhotoRemoveService, DuplicatePhotoRemoveService>();
		services.AddTransient<IReverseGeocodeService, ReverseGeocodeService>();
		services.AddTransient<IReverseGeocodeFetcherService, ReverseGeocodeFetcherService>();
		services.AddTransient<IArchivePipeline, ArchivePipeline>();
		return services;
	}

	/// <summary>
	/// Registers the clients of the reverse geocode providers, with their retries, and the cache of their answers. Needs <see cref="IReverseGeocodeOptions"/>.
	/// </summary>
	/// <param name="services">Service collection.</param>
	/// <param name="apiKeyStore">API keys of the providers.</param>
	/// <param name="userAgent">User agent of the requests.</param>
	/// <param name="useDatabaseCache">Keeps the answers in the archive database (needs <see cref="IDbService"/>), so a later run doesn't ask again; in memory otherwise.</param>
	public static IServiceCollection AddReverseGeocodeServices(this IServiceCollection services, ApiKeyStore apiKeyStore, ProductInfoHeaderValue userAgent, bool useDatabaseCache)
	{
		services.AddSingleton(apiKeyStore);

		if (useDatabaseCache)
		{
			services.AddSingleton<IReverseGeocodeCache<BigDataCloudResponse>, ReverseGeocodeCacheDatabase<BigDataCloudResponse>>();
			services.AddSingleton<IReverseGeocodeCache<GoogleMapsResponse>, ReverseGeocodeCacheDatabase<GoogleMapsResponse>>();
			services.AddSingleton<IReverseGeocodeCache<OpenStreetMapResponse>, ReverseGeocodeCacheDatabase<OpenStreetMapResponse>>();
		}
		else
		{
			services.AddSingleton<IReverseGeocodeCache<BigDataCloudResponse>, ReverseGeocodeCacheMemory<BigDataCloudResponse>>();
			services.AddSingleton<IReverseGeocodeCache<GoogleMapsResponse>, ReverseGeocodeCacheMemory<GoogleMapsResponse>>();
			services.AddSingleton<IReverseGeocodeCache<OpenStreetMapResponse>, ReverseGeocodeCacheMemory<OpenStreetMapResponse>>();
		}

		services.AddReverseGeocodeClient<IBigDataCloudReverseGeocodeService, BigDataCloudReverseGeocodeService>("https://api.bigdatacloud.net/data/reverse-geocode", userAgent);
		services.AddReverseGeocodeClient<IOpenStreetMapFoundationReverseGeocodeService, OpenStreetMapFoundationReverseGeocodeService>("https://nominatim.openstreetmap.org/reverse", userAgent);
		services.AddReverseGeocodeClient<IGoogleMapsReverseGeocodeService, GoogleMapsReverseGeocodeService>("https://maps.googleapis.com/maps/api/geocode/json", userAgent);
		services.AddReverseGeocodeClient<ILocationIqReverseGeocodeService, LocationIqReverseGeocodeService>("https://us1.locationiq.com/v1/reverse.php", userAgent);
		return services;
	}

	private static void AddReverseGeocodeClient<TClient, TImplementation>(this IServiceCollection services, string baseAddress, ProductInfoHeaderValue userAgent)
		where TClient : class where TImplementation : class, TClient
	{
		services.AddHttpClient<TClient, TImplementation>(client =>
		{
			client.BaseAddress = new Uri(baseAddress);
			client.DefaultRequestHeaders.UserAgent.Add(userAgent);
		}).AddResilienceHandler("retry-timeout-pipeline", builder =>
		{
			builder.AddRetry(new HttpRetryStrategyOptions
			{
				MaxRetryAttempts = 10,
				BackoffType = DelayBackoffType.Exponential,
			});

			builder.AddTimeout(TimeSpan.FromSeconds(5));
		});
	}
}

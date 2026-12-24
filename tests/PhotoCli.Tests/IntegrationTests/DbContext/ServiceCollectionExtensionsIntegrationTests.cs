using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// The services <see cref="ServiceCollectionExtensions.AddArchiveReadServices"/> registers, as host applications that read an archive compose them.
/// </summary>
public class ServiceCollectionExtensionsIntegrationTests : IDisposable
{
	private readonly string _folder = Path.Combine(Path.GetTempPath(), "photo-cli-read-services-tests", Guid.NewGuid().ToString("N"));

	public ServiceCollectionExtensionsIntegrationTests()
	{
		Directory.CreateDirectory(_folder);
	}

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		Directory.Delete(_folder, true);
	}

	[Theory]
	[InlineData(true, QueryTrackingBehavior.NoTracking)]
	[InlineData(false, QueryTrackingBehavior.TrackAll)]
	public async Task AddArchiveReadServices_GivenReadOnly_ShouldNotTrackTheEntitiesItReads(bool readOnly, QueryTrackingBehavior expected)
	{
		CopyArchiveFixture();
		await using var serviceProvider = BuildServiceProvider(new ServiceCollection(), readOnly);
		await using var scope = serviceProvider.CreateAsyncScope();

		var photos = await scope.ServiceProvider.GetRequiredService<IDbService>().GetPhotosByDate(null, null, null, 5);

		photos.Should().NotBeEmpty();
		var context = scope.ServiceProvider.GetRequiredService<ArchiveDbContext>();
		context.ChangeTracker.QueryTrackingBehavior.Should().Be(expected);
		context.ChangeTracker.Entries().Any().Should().Be(!readOnly);
	}

	private ServiceProvider BuildServiceProvider(IServiceCollection services, bool readOnly, ToolOptions? toolOptions = null, bool immutable = false)
	{
		services.AddLogging();
		services.AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), readOnly, toolOptions, immutable);
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
	}

	private string DatabasePath => Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName);

	private void CopyArchiveFixture()
	{
		File.Copy(Path.Combine(TestImagesPathHelper.ArchiveFolder(), Constants.ArchiveSQLiteDatabaseFileName), DatabasePath);
	}
}

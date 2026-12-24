using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PhotoCli.Archive.McpTools;

namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// The services <see cref="ServiceCollectionExtensions.AddArchiveReadServices"/> registers, as host applications that read an archive compose them.
/// </summary>
public class ServiceCollectionExtensionsIntegrationTests : IDisposable
{
	// Directly in the temp folder: Dispose deletes it, and nothing is left behind.
	private readonly string _folder = Path.Combine(Path.GetTempPath(), $"photo-cli-read-services-tests-{Guid.NewGuid():N}");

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

	[Fact]
	public async Task AddArchiveReadServices_GivenArchive_ShouldResolveTheQueryToolsAndTheConcreteDbServiceInAValidatedContainer()
	{
		CopyArchiveFixture();
		var services = new ServiceCollection();
		// Hosts register the concrete service to wrap it in their own IDbService.
		services.AddScoped<DbService>();
		await using var serviceProvider = BuildServiceProvider(services, true);
		await using var scope = serviceProvider.CreateAsyncScope();

		(await scope.ServiceProvider.GetRequiredService<IDbService>().TotalPhotoCount()).Should().BePositive();
		(await scope.ServiceProvider.GetRequiredService<DbService>().TotalAlbumCount()).Should().BePositive();
		ActivatorUtilities.CreateInstance<ArchiveQueryMcpTools>(scope.ServiceProvider).Should().NotBeNull();
	}

	[Fact]
	public void AddArchiveReadServices_ShouldRegisterOneScopedIDbService()
	{
		var services = new ServiceCollection();

		services.AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), true);

		// ServiceCollectionDescriptorExtensions.Replace removes only the first registration: a host replacing IDbService must replace the only one.
		services.Should().ContainSingle(d => d.ServiceType == typeof(IDbService)).Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
	}

	[Fact]
	public async Task AddArchiveReadServices_GivenReplacedIDbService_ShouldGiveTheReplacementToTheQueryTools()
	{
		var replacement = new Mock<IDbService>(MockBehavior.Strict);
		replacement.Setup(s => s.GetAllAlbums()).ReturnsAsync([]);
		var services = new ServiceCollection();
		services.AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), true);
		services.Replace(ServiceDescriptor.Scoped(_ => replacement.Object));
		await using var serviceProvider = services.AddLogging().BuildServiceProvider();
		await using var scope = serviceProvider.CreateAsyncScope();

		var result = await ActivatorUtilities.CreateInstance<ArchiveQueryMcpTools>(scope.ServiceProvider).ListAlbums();

		result.Should().Be("[]");
		replacement.Verify(s => s.GetAllAlbums(), Times.Once);
	}

	[Fact]
	public async Task AddArchiveReadServices_GivenHostRegisteredToolOptionsAndFileSystem_ShouldKeepTheHostInstances()
	{
		var hostToolOptions = ToolOptions.Default();
		var archiveFolder = MockFileSystemHelper.Path("/archive");
		var photoBytes = await File.ReadAllBytesAsync(TestImagesPathHelper.ExifSubIfdDirectory.FilePath);
		var hostFileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [MockFileSystemHelper.Combine("/archive", "a.jpg")] = new(photoBytes) });
		var services = new ServiceCollection();
		services.AddSingleton(hostToolOptions);
		services.AddSingleton<System.IO.Abstractions.IFileSystem>(hostFileSystem);

		services.AddArchiveReadServices(new ArchiveDatabaseOptions(archiveFolder), true, ToolOptions.Default());
		await using var serviceProvider = services.AddLogging().BuildServiceProvider();

		serviceProvider.GetRequiredService<ToolOptions>().Should().BeSameAs(hostToolOptions, "the host's registration comes first (TryAdd)");
		var image = await serviceProvider.GetRequiredService<IPhotoImageService>().LoadAndResize("a.jpg", 64, 80);
		image.Status.Should().Be(PhotoImageStatus.Successful, "the photo exists only in the host's file system");
	}

	[Fact]
	public void AddArchiveReadServices_ShouldNotRegisterServicesThatActOnTheHost()
	{
		var services = new ServiceCollection();

		services.AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), true);

		services.Should().NotContain(d => d.ServiceType == typeof(IProcessLauncher), "the query tools are reachable by remote clients");
	}

	[Fact]
	public async Task AddArchiveReadServices_GivenReadOnly_ShouldRefuseWritesAndLeaveTheDatabaseFileUnchanged()
	{
		CopyArchiveFixture();
		var hashBefore = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(DatabasePath)));
		await using (var serviceProvider = BuildServiceProvider(new ServiceCollection(), true))
		{
			await using var scope = serviceProvider.CreateAsyncScope();
			var dbService = scope.ServiceProvider.GetRequiredService<IDbService>();

			var act = () => dbService.NewIndividualAlbum("New album", [PhotoEntityFakes.WithId(1)]);

			(await act.Should().ThrowAsync<DbUpdateException>()).WithInnerException<SqliteException>().Which.SqliteErrorCode.Should().Be(8, "SQLITE_READONLY");
		}

		SqliteConnection.ClearAllPools();
		Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(DatabasePath))).Should().Be(hashBefore);
	}

	[Fact]
	public async Task AddArchiveReadServices_GivenReadOnlyAndMissingDatabase_ShouldNotCreateIt()
	{
		await using var serviceProvider = BuildServiceProvider(new ServiceCollection(), true);
		await using var scope = serviceProvider.CreateAsyncScope();

		var act = () => scope.ServiceProvider.GetRequiredService<IDbService>().TotalPhotoCount();

		(await act.Should().ThrowAsync<SqliteException>()).Which.SqliteErrorCode.Should().Be(14, "SQLITE_CANTOPEN");
		File.Exists(DatabasePath).Should().BeFalse();
	}

	[Fact]
	public async Task IArchiveDbContextProvider_ShouldGiveTheContextOfItsScope()
	{
		CopyArchiveFixture();
		await using var serviceProvider = BuildServiceProvider(new ServiceCollection(), true);
		await using var scope = serviceProvider.CreateAsyncScope();
		await using var otherScope = serviceProvider.CreateAsyncScope();

		var context = scope.ServiceProvider.GetRequiredService<IArchiveDbContextProvider>().CreateOrGetInstance();

		context.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ArchiveDbContext>());
		context.Should().NotBeSameAs(otherScope.ServiceProvider.GetRequiredService<IArchiveDbContextProvider>().CreateOrGetInstance());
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

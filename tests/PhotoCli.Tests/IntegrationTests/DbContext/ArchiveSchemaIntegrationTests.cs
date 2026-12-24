using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Tests.IntegrationTests.DbContext;

public class ArchiveSchemaIntegrationTests : IDisposable
{
	private readonly string _folder = Path.Combine(Path.GetTempPath(), "photo-cli-schema-tests", Guid.NewGuid().ToString("N"));

	public ArchiveSchemaIntegrationTests()
	{
		Directory.CreateDirectory(_folder);
	}

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		Directory.Delete(_folder, true);
	}

	[Fact]
	public void LatestMigrationId_ShouldBeTheLastMigrationOfTheContext()
	{
		using var context = CreateContext(Path.Combine(_folder, "design.sqlite3"), false);

		context.Database.GetMigrations().Last().Should().Be(ArchiveSchema.LatestMigrationId);
	}

	[Fact]
	public void Model_ShouldMatchTheMigrationsSnapshot()
	{
		using var context = CreateContext(Path.Combine(_folder, "design.sqlite3"), false);

		context.Database.HasPendingModelChanges().Should().BeFalse("a change to the archive model needs a new migration (and ArchiveSchema.LatestMigrationId)");
	}

	[Fact]
	public async Task Check_GivenMigratedDatabaseOnReadOnlyConnection_ShouldBeCompatible()
	{
		var databasePath = await CreateMigratedDatabase();
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.Compatible);
		result.IsCompatible.Should().BeTrue();
		result.LatestAppliedMigrationId.Should().Be(ArchiveSchema.LatestMigrationId);
	}

	[Fact]
	public async Task Check_GivenDatabaseWithUnknownNewerMigration_ShouldBeNewerThanSupported()
	{
		var databasePath = await CreateMigratedDatabase();
		await ExecuteSql(databasePath, "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('29991231000000_future-column', '99.0.0')");
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.NewerThanSupported);
		result.UnknownMigrationIds.Should().Equal("29991231000000_future-column");
		result.Message.Should().Contain("newer photo-cli");
	}

	[Fact]
	public async Task Check_GivenDatabaseMissingTheLatestMigration_ShouldBeOlderThanSupported()
	{
		var databasePath = await CreateMigratedDatabase();
		await ExecuteSql(databasePath, $"DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{ArchiveSchema.LatestMigrationId}'");
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.OlderThanSupported);
		result.PendingMigrationIds.Should().Equal(ArchiveSchema.LatestMigrationId);
	}

	[Fact]
	public async Task Check_GivenMissingDatabaseFileOnReadOnlyConnection_ShouldBeDatabaseNotFound()
	{
		await using var context = CreateContext(Path.Combine(_folder, "missing.sqlite3"), true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.DatabaseNotFound);
	}

	[Fact]
	public async Task Check_GivenEmptySqliteDatabase_ShouldBeNotAnArchive()
	{
		var databasePath = Path.Combine(_folder, "empty.sqlite3");
		await ExecuteSql(databasePath, "CREATE TABLE other (id INTEGER)");
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.NotAnArchive);
	}

	[Fact]
	public async Task Check_GivenFileThatIsNotSqlite_ShouldBeNotAnArchive()
	{
		var databasePath = Path.Combine(_folder, "text.sqlite3");
		await File.WriteAllTextAsync(databasePath, new string('x', 4096));
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.NotAnArchive);
	}

	[Fact]
	public async Task Check_GivenArchiveFixtureOfTheTests_ShouldBeCompatible()
	{
		var databasePath = Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName);
		File.Copy(Path.Combine("TestImages", "ArchiveUnix", Constants.ArchiveSQLiteDatabaseFileName), databasePath);
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.Compatible);
	}

	[Fact]
	public async Task Check_GivenWalArchiveInReadOnlyFolder_ShouldOnlyOpenImmutable()
	{
		if (OperatingSystem.IsWindows())
			return;
		var readOnlyFolder = Path.Combine(_folder, "read only folder #1");
		Directory.CreateDirectory(readOnlyFolder);
		var databasePath = Path.Combine(readOnlyFolder, Constants.ArchiveSQLiteDatabaseFileName);
		File.Copy(Path.Combine("TestImages", "ArchiveUnix", Constants.ArchiveSQLiteDatabaseFileName), databasePath);
		File.SetUnixFileMode(readOnlyFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			await using (var readOnly = CreateContext(databasePath, true))
				(await ArchiveSchema.Check(readOnly)).Status.Should().Be(ArchiveSchemaStatus.DatabaseNotFound);

			await using var immutable = CreateContext(databasePath, true, immutable: true);
			(await ArchiveSchema.Check(immutable)).Status.Should().Be(ArchiveSchemaStatus.Compatible);
			(await immutable.Photos.CountAsync()).Should().BePositive();
			Directory.GetFiles(readOnlyFolder).Should().ContainSingle();
		}
		finally
		{
			SqliteConnection.ClearAllPools();
			File.SetUnixFileMode(readOnlyFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	public void ArchiveConnectionString_GivenImmutableWithoutReadOnly_ShouldThrow()
	{
		var act = () => ServiceCollectionExtensions.ArchiveConnectionString(new ArchiveDatabaseOptions(_folder), false, immutable: true);

		act.Should().Throw<ArgumentException>();
	}

	[Theory]
	[InlineData(@"\\nas\share\photos\photo-cli.sqlite3", true, "file:////nas/share/photos/photo-cli.sqlite3")]
	[InlineData(@"C:\Users\me\my photos #1\photo-cli.sqlite3", true, "file:///C:/Users/me/my%20photos%20%231/photo-cli.sqlite3")]
	[InlineData("/Volumes/nas/a b?/100%/photo-cli.sqlite3", false, "file:///Volumes/nas/a%20b%3F/100%25/photo-cli.sqlite3")]
	[InlineData("/fotoğraflar/photo-cli.sqlite3", false, "file:///foto%C4%9Fraflar/photo-cli.sqlite3")]
	[InlineData(@"/back\slash/photo-cli.sqlite3", false, "file:///back%5Cslash/photo-cli.sqlite3")]
	public void SqliteFileUri_GivenFullPath_ShouldBuildUriSqliteReadsAsThatPath(string fullPath, bool isWindows, string expectedUri)
	{
		ServiceCollectionExtensions.SqliteFileUri(fullPath, isWindows).Should().Be(expectedUri);
	}

	[Fact]
	public async Task ArchiveConnectionString_GivenImmutableAndSpecialCharactersInPath_ShouldOpenThatFile()
	{
		var folder = Path.Combine(_folder, OperatingSystem.IsWindows() ? "a b #1 % ğ" : "a b #1 ?% ğ");
		Directory.CreateDirectory(folder);
		var databasePath = Path.Combine(folder, Constants.ArchiveSQLiteDatabaseFileName);
		File.Copy(Path.Combine("TestImages", "ArchiveUnix", Constants.ArchiveSQLiteDatabaseFileName), databasePath);

		await using var immutable = CreateContext(databasePath, true, immutable: true);

		(await ArchiveSchema.Check(immutable)).Status.Should().Be(ArchiveSchemaStatus.Compatible);
	}

	[Theory]
	[InlineData(new[] { "1_a", "2_b" }, new[] { "1_a", "2_b" }, ArchiveSchemaStatus.Compatible)]
	[InlineData(new[] { "1_a", "2_b" }, new[] { "1_a" }, ArchiveSchemaStatus.OlderThanSupported)]
	[InlineData(new[] { "1_a", "2_b" }, new[] { "1_a", "2_b", "3_c" }, ArchiveSchemaStatus.NewerThanSupported)]
	[InlineData(new[] { "1_a", "2_b" }, new[] { "1_a", "3_c" }, ArchiveSchemaStatus.NewerThanSupported)]
	[InlineData(new[] { "1_a" }, new string[0], ArchiveSchemaStatus.NotAnArchive)]
	public void Compare_GivenMigrationLists_ShouldReturnExpectedStatus(string[] known, string[] applied, ArchiveSchemaStatus expected)
	{
		ArchiveSchema.Compare(known, applied).Status.Should().Be(expected);
	}

	private async Task<string> CreateMigratedDatabase()
	{
		var databasePath = Path.Combine(_folder, $"{Guid.NewGuid():N}.sqlite3");
		await using var context = CreateContext(databasePath, false);
		await context.Database.MigrateAsync();
		return databasePath;
	}

	private static ArchiveDbContext CreateContext(string databasePath, bool readOnly, bool immutable = false)
	{
		var connectionString = ServiceCollectionExtensions.ArchiveConnectionString(new ArchiveDatabaseOptions(Path.GetDirectoryName(databasePath)!, databasePath), readOnly, immutable);
		var options = new DbContextOptionsBuilder<ArchiveDbContext>().UseSqlite(connectionString).Options;
		return new ArchiveDbContext(options);
	}

	private static async Task ExecuteSql(string databasePath, string sql)
	{
		await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
		await connection.OpenAsync();
		await using var command = connection.CreateCommand();
		command.CommandText = sql;
		await command.ExecuteNonQueryAsync();
	}
}

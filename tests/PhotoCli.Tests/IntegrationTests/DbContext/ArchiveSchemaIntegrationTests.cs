using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SQLitePCL;

namespace PhotoCli.Tests.IntegrationTests.DbContext;

public class ArchiveSchemaIntegrationTests : IDisposable
{
	// Directly in the temp folder: Dispose deletes it, and nothing is left behind.
	private readonly string _folder = Path.Combine(Path.GetTempPath(), $"photo-cli-schema-tests-{Guid.NewGuid():N}");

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
	public async Task Check_GivenCorruptedDatabasePages_ShouldBeUnreadableInsteadOfThrowing()
	{
		var databasePath = await CreateMigratedDatabase();
		SqliteConnection.ClearAllPools();
		await using (var file = File.OpenWrite(databasePath))
		{
			// The b-tree of the schema table starts after the 100 byte header of the first page.
			file.Position = 100;
			await file.WriteAsync(Enumerable.Repeat((byte)0xFF, 3996).ToArray());
		}
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.Unreadable);
		result.IsCompatible.Should().BeFalse();
	}

	[Fact]
	public async Task Check_GivenTruncatedDatabaseFile_ShouldBeUnreadableInsteadOfThrowing()
	{
		var databasePath = Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName);
		File.Copy(Path.Combine("TestImages", "ArchiveUnix", Constants.ArchiveSQLiteDatabaseFileName), databasePath);
		await using (var file = File.OpenWrite(databasePath))
		{
			// An interrupted copy or sync: the header and the schema table are there, the pages they point to aren't.
			file.SetLength(file.Length / 4);
		}
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.Unreadable);
	}

	[Fact]
	public async Task Check_GivenZeroByteFile_ShouldBeNotAnArchive()
	{
		var databasePath = Path.Combine(_folder, "zero.sqlite3");
		await File.WriteAllBytesAsync(databasePath, []);
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.NotAnArchive);
	}

	[Fact]
	public async Task Check_GivenHistoryTableWithoutRows_ShouldBeNotAnArchive()
	{
		var databasePath = await CreateMigratedDatabase();
		await ExecuteSql(databasePath, "DELETE FROM \"__EFMigrationsHistory\"");
		await using var context = CreateContext(databasePath, true);

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.NotAnArchive);
		result.LatestAppliedMigrationId.Should().BeNull();
	}

	[Fact]
	public async Task Check_GivenFolderInsteadOfFile_ShouldReturnAStatusInsteadOfThrowing()
	{
		var folderPath = Path.Combine(_folder, "folder.sqlite3");
		Directory.CreateDirectory(folderPath);
		await using var context = CreateContext(folderPath, true);

		var result = await ArchiveSchema.Check(context);

		// SQLite can't open a folder on Windows (SQLITE_CANTOPEN), elsewhere it opens it and fails to read it (SQLITE_IOERR).
		result.Status.Should().BeOneOf(ArchiveSchemaStatus.DatabaseNotFound, ArchiveSchemaStatus.Unreadable);
	}

	[Fact]
	public async Task Check_GivenFileWithoutReadPermission_ShouldBeDatabaseNotFound()
	{
		// root reads every file whatever its permissions.
		if (OperatingSystem.IsWindows() || Environment.UserName == "root")
		{
			return;
		}
		var databasePath = await CreateMigratedDatabase();
		// SQLite reuses the file descriptor of a pooled connection to the same file, which would read the file anyway.
		SqliteConnection.ClearAllPools();
		File.SetUnixFileMode(databasePath, UnixFileMode.None);
		try
		{
			await using var context = CreateContext(databasePath, true);

			var result = await ArchiveSchema.Check(context);

			result.Status.Should().Be(ArchiveSchemaStatus.DatabaseNotFound);
		}
		finally
		{
			File.SetUnixFileMode(databasePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	public static TheoryData<int, int> LockingErrorCodes = new()
	{
		// The -shm file of a WAL database can't be created, sized, mapped or locked: the usual 'disk I/O error' of a network mount (SMB, NFS).
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_SHMOPEN },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_SHMSIZE },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_SHMMAP },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_SHMLOCK },
		// The database file itself can't be locked.
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_LOCK },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_RDLOCK },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_UNLOCK },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_CHECKRESERVEDLOCK },
		// The locks of the -shm file don't keep the WAL index consistent ('locking protocol'): a network mount sharing no memory between its clients.
		{ raw.SQLITE_PROTOCOL, raw.SQLITE_PROTOCOL },
	};

	[Theory]
	[MemberData(nameof(LockingErrorCodes))]
	public async Task Check_GivenFileSystemThatCantLockTheDatabase_ShouldBeDatabaseNotFoundSoItIsOpenedImmutable(int errorCode, int extendedErrorCode)
	{
		var databasePath = await CreateMigratedDatabase();
		await using var context = CreateContext(databasePath, true, interceptor: new ThrowingCommandInterceptor(new SqliteException("can't lock", errorCode, extendedErrorCode)));

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.DatabaseNotFound);
	}

	public static TheoryData<int, int> DamageErrorCodes = new()
	{
		{ raw.SQLITE_CORRUPT, raw.SQLITE_CORRUPT },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_READ },
		{ raw.SQLITE_IOERR, raw.SQLITE_IOERR_SHORT_READ },
	};

	[Theory]
	[MemberData(nameof(DamageErrorCodes))]
	public async Task Check_GivenDamagedPagesOrReadError_ShouldBeUnreadable(int errorCode, int extendedErrorCode)
	{
		var databasePath = await CreateMigratedDatabase();
		await using var context = CreateContext(databasePath, true, interceptor: new ThrowingCommandInterceptor(new SqliteException("damaged", errorCode, extendedErrorCode)));

		var result = await ArchiveSchema.Check(context);

		result.Status.Should().Be(ArchiveSchemaStatus.Unreadable);
	}

	public static TheoryData<int, int> TransientErrorCodes = new()
	{
		// Say nothing about the file and may pass on a retry: another program writes to the database or recovers it after a crash, the query was interrupted,
		// memory ran out.
		{ raw.SQLITE_BUSY, raw.SQLITE_BUSY },
		{ raw.SQLITE_BUSY, raw.SQLITE_BUSY_RECOVERY },
		{ raw.SQLITE_LOCKED, raw.SQLITE_LOCKED },
		{ raw.SQLITE_INTERRUPT, raw.SQLITE_INTERRUPT },
		{ raw.SQLITE_NOMEM, raw.SQLITE_NOMEM },
	};

	[Theory]
	[MemberData(nameof(TransientErrorCodes))]
	public async Task Check_GivenTransientError_ShouldThrowItInsteadOfReportingTheDatabaseDamaged(int errorCode, int extendedErrorCode)
	{
		var databasePath = await CreateMigratedDatabase();
		await using var context = CreateContext(databasePath, true, interceptor: new ThrowingCommandInterceptor(new SqliteException("transient", errorCode, extendedErrorCode)));

		var act = () => ArchiveSchema.Check(context);

		(await act.Should().ThrowAsync<SqliteException>()).Which.SqliteErrorCode.Should().Be(errorCode);
	}

	[Fact]
	public async Task Check_GivenDatabaseLockedByAWriter_ShouldThrowBusyInsteadOfReportingItDamaged()
	{
		var databasePath = await CreateMigratedDatabase();
		// Leaving WAL needs the only connection to the database: close the pooled one of the migration.
		SqliteConnection.ClearAllPools();
		await using var writer = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
		await writer.OpenAsync();
		await using (var command = writer.CreateCommand())
		{
			// An exclusive lock taken by a write keeps every reader out until the writer closes, as a long `photo-cli archive` run on a rollback journal does.
			command.CommandText = "PRAGMA journal_mode = DELETE; PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE;";
			await command.ExecuteNonQueryAsync();
		}
		var connectionString = new SqliteConnectionStringBuilder(ServiceCollectionExtensions.ArchiveConnectionString(new ArchiveDatabaseOptions(_folder, databasePath), true, false))
		{
			DefaultTimeout = 1,
		}.ToString();
		await using var context = new ArchiveDbContext(new DbContextOptionsBuilder<ArchiveDbContext>().UseSqlite(connectionString).Options);

		var act = () => ArchiveSchema.Check(context);

		(await act.Should().ThrowAsync<SqliteException>()).Which.SqliteErrorCode.Should().Be(raw.SQLITE_BUSY);
	}

	[Fact]
	public async Task Check_GivenCanceledToken_ShouldThrowOperationCanceledException()
	{
		var databasePath = await CreateMigratedDatabase();
		await using var context = CreateContext(databasePath, true);

		var act = () => ArchiveSchema.Check(context, new CancellationToken(true));

		await act.Should().ThrowAsync<OperationCanceledException>();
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
		if (OperatingSystem.IsWindows() || Environment.UserName == "root")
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
	// Path.GetFullPath keeps the extended-length prefix: Windows reads //?/C:/... as the device path \\?\C:\...
	[InlineData(@"\\?\C:\photos\photo-cli.sqlite3", true, "file:////%3F/C:/photos/photo-cli.sqlite3")]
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

	[Fact]
	public void Compare_GivenUnorderedAppliedIds_ShouldReportTheOrdinalLatest()
	{
		ArchiveSchema.Compare(["1_a", "2_b"], ["2_b", "1_a"]).LatestAppliedMigrationId.Should().Be("2_b");
	}

	[Fact]
	public void Compare_GivenUnknownAndPendingMigrations_ShouldListBoth()
	{
		var result = ArchiveSchema.Compare(["1_a", "2_b"], ["1_a", "3_c"]);

		result.UnknownMigrationIds.Should().Equal("3_c");
		result.PendingMigrationIds.Should().Equal("2_b");
	}

	[Theory]
	[InlineData(ArchiveSchemaStatus.Compatible, "1_a", "Archive database schema is compatible (1_a).")]
	[InlineData(ArchiveSchemaStatus.DatabaseNotFound, null, "Archive database file is not found or can't be opened (in a read-only folder, open it immutable).")]
	[InlineData(ArchiveSchemaStatus.NotAnArchive, null, "The file is not a photo-cli archive database.")]
	[InlineData(ArchiveSchemaStatus.OlderThanSupported, "1_a",
		"Archive database was created by an older photo-cli version (1_a). Run `photo-cli archive` with the current photo-cli version to upgrade it.")]
	[InlineData(ArchiveSchemaStatus.OlderThanSupported, null,
		"Archive database was created by an older photo-cli version (none). Run `photo-cli archive` with the current photo-cli version to upgrade it.")]
	[InlineData(ArchiveSchemaStatus.NewerThanSupported, "3_c", "Archive database was created by a newer photo-cli version (3_c). Update this application to read it.")]
	[InlineData(ArchiveSchemaStatus.Unreadable, null,
		"Archive database file can't be read: it may be damaged (for example by an interrupted copy or sync), or the disk or network share holding it failed to read it.")]
	public void Message_GivenEachStatus_ShouldDescribeIt(ArchiveSchemaStatus status, string? latestAppliedMigrationId, string expectedMessage)
	{
		var unknown = status == ArchiveSchemaStatus.NewerThanSupported ? new[] { "3_c" } : [];

		new ArchiveSchemaCheckResult(status, latestAppliedMigrationId, unknown, []).Message.Should().Be(expectedMessage);
	}

	private async Task<string> CreateMigratedDatabase()
	{
		var databasePath = Path.Combine(_folder, $"{Guid.NewGuid():N}.sqlite3");
		await using var context = CreateContext(databasePath, false);
		await context.Database.MigrateAsync();
		return databasePath;
	}

	private static ArchiveDbContext CreateContext(string databasePath, bool readOnly, bool immutable = false, IInterceptor? interceptor = null)
	{
		var connectionString = ServiceCollectionExtensions.ArchiveConnectionString(new ArchiveDatabaseOptions(Path.GetDirectoryName(databasePath)!, databasePath), readOnly, immutable);
		var optionsBuilder = new DbContextOptionsBuilder<ArchiveDbContext>().UseSqlite(connectionString);
		if (interceptor != null)
		{
			optionsBuilder.AddInterceptors(interceptor);
		}
		return new ArchiveDbContext(optionsBuilder.Options);
	}

	/// <summary>
	/// Fails every query with the given SQLite error, as SQLite would report it.
	/// </summary>
	private sealed class ThrowingCommandInterceptor(SqliteException exception) : DbCommandInterceptor
	{
		public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
			CancellationToken cancellationToken = default) => throw exception;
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

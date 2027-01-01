using FluentValidation;
using FluentValidation.Results;
using Microsoft.Data.Sqlite;

namespace PhotoCli.Tests.IntegrationTests.DbContext;

public class McpServerStartupIntegrationTests : IDisposable
{
	// Directly in the temp folder: Dispose deletes it, and nothing is left behind.
	private readonly string _folder = Path.Combine(Path.GetTempPath(), $"photo-cli-mcp-startup-tests-{Guid.NewGuid():N}");
	private readonly StringWriter _error = new();
	private readonly System.IO.Abstractions.FileSystem _fileSystem = new();

	public McpServerStartupIntegrationTests()
	{
		Directory.CreateDirectory(_folder);
	}

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		Directory.Delete(_folder, true);
		_error.Dispose();
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenFolderWithoutDatabase_ShouldReturnNoArchiveDatabaseFoundAndNotCreateIt()
	{
		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error);

		exitCode.Should().Be(ExitCode.NoArchiveDatabaseFound);
		_error.ToString().Should().Contain("Archive database not found").And.Contain(Constants.ArchiveSQLiteDatabaseFileName);
		Directory.GetFiles(_folder).Should().BeEmpty();
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenArchive_ShouldReturnNoExitCodeAndNotImmutable()
	{
		CopyArchiveFixture(_folder);

		var (exitCode, immutable) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error);

		exitCode.Should().BeNull();
		immutable.Should().BeFalse();
		_error.ToString().Should().BeEmpty();
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenCustomDatabasePath_ShouldCheckThatFile()
	{
		var databasePath = Path.Combine(_folder, "custom.sqlite3");
		File.Copy(ArchiveFixturePath, databasePath);

		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(Path.Combine(_folder, "photos"), databasePath), _fileSystem, _error);

		exitCode.Should().BeNull();
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenFileThatIsNotAnArchive_ShouldReturnArchiveDatabaseIncompatible()
	{
		await File.WriteAllTextAsync(Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName), new string('x', 4096));

		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error);

		exitCode.Should().Be(ExitCode.ArchiveDatabaseIncompatible);
		_error.ToString().Should().Contain("not a photo-cli archive");
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenTruncatedArchive_ShouldReturnArchiveDatabaseIncompatibleInsteadOfThrowing()
	{
		CopyArchiveFixture(_folder);
		await using (var file = File.OpenWrite(Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName)))
		{
			file.SetLength(file.Length / 4);
		}

		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error);

		exitCode.Should().Be(ExitCode.ArchiveDatabaseIncompatible);
		_error.ToString().Should().Contain("can't be read");
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenArchiveOfNewerVersion_ShouldReturnArchiveDatabaseIncompatible()
	{
		CopyArchiveFixture(_folder);
		await ExecuteSql(Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName),
			"INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('29991231000000_future-column', '99.0.0')");

		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error);

		exitCode.Should().Be(ExitCode.ArchiveDatabaseIncompatible);
		_error.ToString().Should().Contain("newer photo-cli");
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenArchiveInReadOnlyFolder_ShouldOpenItImmutable()
	{
		if (OperatingSystem.IsWindows() || Environment.UserName == "root")
		{
			return;
		}
		var readOnlyFolder = Path.Combine(_folder, "read only");
		Directory.CreateDirectory(readOnlyFolder);
		CopyArchiveFixture(readOnlyFolder);
		File.SetUnixFileMode(readOnlyFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var (exitCode, immutable) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(readOnlyFolder), _fileSystem, _error);

			exitCode.Should().BeNull();
			immutable.Should().BeTrue();
			Directory.GetFiles(readOnlyFolder).Should().ContainSingle();
		}
		finally
		{
			SqliteConnection.ClearAllPools();
			File.SetUnixFileMode(readOnlyFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	public async Task CheckArchiveDatabase_GivenArchiveLockedByAWriter_ShouldWriteOneLineAndReturnArchiveDatabaseLockedInsteadOfThrowing()
	{
		CopyArchiveFixture(_folder);
		var databasePath = Path.Combine(_folder, Constants.ArchiveSQLiteDatabaseFileName);
		await using var writer = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
		await writer.OpenAsync();
		await using (var command = writer.CreateCommand())
		{
			// An exclusive lock taken by a write keeps every reader out until the writer closes, as a long `photo-cli archive` run on a rollback journal does.
			command.CommandText = "PRAGMA journal_mode = DELETE; PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE;";
			await command.ExecuteNonQueryAsync();
		}

		var (exitCode, _) = await McpServerStartup.CheckArchiveDatabase(new ArchiveDatabaseOptions(_folder), _fileSystem, _error, lockTimeoutSeconds: 1);

		exitCode.Should().Be(ExitCode.ArchiveDatabaseLocked);
		var errorLines = _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
		errorLines.Should().ContainSingle().Which.Should().Contain("locked").And.Contain(databasePath).And.NotContain("damaged");
	}

	[Fact]
	public void ValidateToolOptions_GivenInvalidSettings_ShouldWriteErrorsAndReturnAppSettingsInvalidFile()
	{
		var validator = new Mock<IValidator<ToolOptions>>();
		validator.Setup(s => s.Validate(It.IsAny<ToolOptions>())).Returns(new ValidationResult([new ValidationFailure("MacOsCommand", "MacOsCommand is required")]));

		var exitCode = McpServerStartup.ValidateToolOptions(ToolOptions.Default(), validator.Object, _fileSystem, _error);

		exitCode.Should().Be(ExitCode.AppSettingsInvalidFile);
		_error.ToString().Should().Contain("has some invalid settings").And.Contain("MacOsCommand is required");
	}

	[Fact]
	public void ValidateToolOptions_GivenDefaultSettings_ShouldReturnNull()
	{
		var exitCode = McpServerStartup.ValidateToolOptions(ToolOptions.Default(), new ToolOptionsValidator(NullLogger<ToolOptionsValidator>.Instance), _fileSystem, _error);

		exitCode.Should().BeNull();
		_error.ToString().Should().BeEmpty();
	}

	private static string ArchiveFixturePath => Path.Combine("TestImages", "ArchiveUnix", Constants.ArchiveSQLiteDatabaseFileName);

	private static void CopyArchiveFixture(string folder)
	{
		File.Copy(ArchiveFixturePath, Path.Combine(folder, Constants.ArchiveSQLiteDatabaseFileName));
	}

	private static async Task ExecuteSql(string databasePath, string sql)
	{
		await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
		await connection.OpenAsync();
		await using var command = connection.CreateCommand();
		command.CommandText = sql;
		await command.ExecuteNonQueryAsync();
	}
}

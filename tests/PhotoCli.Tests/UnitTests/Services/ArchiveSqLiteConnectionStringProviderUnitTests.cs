using Microsoft.Data.Sqlite;

namespace PhotoCli.Tests.UnitTests.Services;

public class ArchiveSqLiteConnectionStringProviderUnitTests
{
	public static TheoryData<ArchiveDatabaseOptions, string> ArchiveOptionsWithExpectedDataSources = new()
	{
		{
			new ArchiveDatabaseOptions("single-folder"),
			Path.Combine("single-folder", "photo-cli.sqlite3")
		},
		{
			new ArchiveDatabaseOptions("multi/level/folder"),
			Path.Combine("multi/level/folder", "photo-cli.sqlite3")
		},
		{
			new ArchiveDatabaseOptions("archive-folder", "/custom/path/my-archive.sqlite3"),
			"/custom/path/my-archive.sqlite3"
		},
		{
			new ArchiveDatabaseOptions("multi/level/folder", "relative/custom.sqlite3"),
			"relative/custom.sqlite3"
		},
		{
			// Connection string syntax in the path stays part of the path.
			new ArchiveDatabaseOptions("photos;Mode=ReadOnly"),
			Path.Combine("photos;Mode=ReadOnly", "photo-cli.sqlite3")
		},
		{
			new ArchiveDatabaseOptions("archive", "/my \"quoted\" folder/db.sqlite3"),
			"/my \"quoted\" folder/db.sqlite3"
		},
	};

	[Theory]
	[MemberData(nameof(ArchiveOptionsWithExpectedDataSources))]
	public void Value_GivenArchiveOptions_ShouldBeReadWriteConnectionToTheDatabaseFile(ArchiveDatabaseOptions archiveDatabaseOptions, string expectedDataSource)
	{
		var sut = new ArchiveIsqLiteConnectionStringProvider(archiveDatabaseOptions);

		var connectionString = new SqliteConnectionStringBuilder(sut.Value);
		connectionString.DataSource.Should().Be(expectedDataSource);
		connectionString.Mode.Should().Be(SqliteOpenMode.ReadWriteCreate);
	}
}

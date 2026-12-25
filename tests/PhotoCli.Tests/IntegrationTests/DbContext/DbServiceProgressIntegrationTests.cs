namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// Every progress <see cref="DbService"/> starts is finished, also when the method returns early with a failed result.
/// </summary>
public class DbServiceProgressIntegrationTests
{
	private readonly Mock<IConsoleWriter> _consoleWriterMock = new();
	private readonly DbService _sut;

	public DbServiceProgressIntegrationTests()
	{
		var archiveDbContextProvider = new ArchiveDbContextProvider(new InMemorySQLiteConnectionStringProvider(), new Mock<IFileService>().Object, ArchiveDatabaseOptionsFakes.Valid(),
			NullLogger<ArchiveDbContextProvider>.Instance);
		_sut = new DbService(archiveDbContextProvider, ToolOptions.Default(), StatisticsFakes.Empty(), _consoleWriterMock.Object, NullLogger<DbService>.Instance);
	}

	[Fact]
	public async Task NewIndividualAlbum_GivenNoPhotos_ShouldFinishItsProgress()
	{
		var albumResult = await _sut.NewIndividualAlbum("album", []);

		albumResult.Should().Be(AlbumResult.NoPhotosToAddInAlbum);
		VerifyEveryStartedProgressFinishedOnce();
	}

	[Fact]
	public async Task UpdateIndividualAlbum_GivenNotExistingAlbum_ShouldFinishItsProgress()
	{
		var albumResult = await _sut.UpdateIndividualAlbum(1, [PhotoEntityFakes.CreateWithExifData(id: 1)]);

		albumResult.Should().Be(AlbumResult.AlbumNotFound);
		VerifyEveryStartedProgressFinishedOnce();
	}

	[Fact]
	public async Task UpdateDateRangeAlbum_GivenNotExistingAlbum_ShouldFinishItsOwnProgress()
	{
		var albumResult = await _sut.UpdateDateRangeAlbum(1, AlbumDateRangeFakes.Valid(), []);

		albumResult.Should().Be(AlbumResult.AlbumNotFound);
		_consoleWriterMock.Verify(v => v.ProgressStart("Updating date range album", null), Times.Once);
		VerifyEveryStartedProgressFinishedOnce();
	}

	[Fact]
	public async Task NewDateRangeAlbum_GivenSuccessfulSave_ShouldFinishItsProgressOnce()
	{
		var albumResult = await _sut.NewDateRangeAlbum("album", AlbumDateRangeFakes.Valid(), []);

		albumResult.Should().Be(AlbumResult.Successful);
		VerifyEveryStartedProgressFinishedOnce();
	}

	private void VerifyEveryStartedProgressFinishedOnce()
	{
		var startedProgressNames = _consoleWriterMock.Invocations.Where(i => i.Method.Name == nameof(IConsoleWriter.ProgressStart)).Select(i => (string)i.Arguments[0]).ToList();
		var finishedProgressNames = _consoleWriterMock.Invocations.Where(i => i.Method.Name == nameof(IConsoleWriter.ProgressFinish)).Select(i => (string)i.Arguments[0]).ToList();
		startedProgressNames.Should().ContainSingle();
		finishedProgressNames.Should().Equal(startedProgressNames);
	}
}

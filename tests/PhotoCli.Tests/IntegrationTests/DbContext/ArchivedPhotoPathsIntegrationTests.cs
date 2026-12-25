namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// <see cref="DbService.GetArchivedPhotoPaths"/>: tells the photo files of the archive folder that have a record in the archive database from those a stopped run
/// left without one.
/// </summary>
public class ArchivedPhotoPathsIntegrationTests : DbServiceIntegrationTestsBase
{
	[Fact]
	public async Task GetArchivedPhotoPaths_GivenPathsWithAndWithoutRecord_ShouldReturnOnlyThePathsWithRecord()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 1));

		var archivedPaths = await sut.GetArchivedPhotoPaths(["2008/10/22/photo.jpg", "2008/10/22/other.jpg"]);

		archivedPaths.Should().BeEquivalentTo(["2008/10/22/photo.jpg"]);
	}

	[Fact]
	public async Task GetArchivedPhotoPaths_GivenOtherSeparatorThanTheStoredPath_ShouldReturnThePathAsGiven()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: @"2008\10\22\photo.jpg", id: 1),
			PhotoEntityFakes.CreateWithExifData(path: "2009/01/02/photo.jpg", id: 2));

		var archivedPaths = await sut.GetArchivedPhotoPaths(["2008/10/22/photo.jpg", @"2009\01\02\photo.jpg"]);

		archivedPaths.Should().BeEquivalentTo(["2008/10/22/photo.jpg", @"2009\01\02\photo.jpg"]);
	}

	[Fact]
	public async Task GetArchivedPhotoPaths_GivenDeletedPhoto_ShouldReturnItsPath()
	{
		// The record exists: archiving the file again would add a second one.
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 1) with { IsDeleted = true });

		var archivedPaths = await sut.GetArchivedPhotoPaths(["2008/10/22/photo.jpg"]);

		archivedPaths.Should().BeEquivalentTo(["2008/10/22/photo.jpg"]);
	}

	[Fact]
	public async Task GetArchivedPhotoPaths_GivenNoPath_ShouldReturnEmpty()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 1));

		(await sut.GetArchivedPhotoPaths([])).Should().BeEmpty();
	}

	[Fact]
	public async Task GetArchivedPhotoPaths_GivenMorePathsThanOneQueryTakes_ShouldFindThePathsOfEveryChunk()
	{
		var photos = Enumerable.Range(1, 1200).Select(id => PhotoEntityFakes.CreateWithExifData(path: $"2008/10/22/photo-{id}.jpg", id: id)).ToArray();
		var sut = await DbServiceSetupWithPhotos(photos);
		var paths = photos.Select(photo => photo.Path).Append("2008/10/22/without-record.jpg").ToList();

		var archivedPaths = await sut.GetArchivedPhotoPaths(paths);

		archivedPaths.Should().BeEquivalentTo(photos.Select(photo => photo.Path));
	}

	private static async Task<DbService> DbServiceSetupWithPhotos(params PhotoEntity[] photos)
	{
		var (dbService, archiveDbContextProvider) = DbServiceSetup();
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(photos);
		await archiveDbContext.SaveChangesAsync();
		return dbService;
	}
}

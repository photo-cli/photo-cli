namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// <see cref="DbService.GetPhotoByPath"/> with the path separators of another platform: an archive created on Windows stores its paths with backslashes,
/// and a client reading the archive elsewhere (an MCP client of get_photo and view_photo) can write them with forward slashes, or the other way around.
/// </summary>
public class PhotoByPathIntegrationTests : DbServiceIntegrationTestsBase
{
	[Fact]
	public async Task GetPhotoByPath_GivenForwardSlashesForBackslashStoredPath_ShouldFindIt()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: @"2008\10\22\photo.jpg", id: 1));

		var photo = await sut.GetPhotoByPath("2008/10/22/photo.jpg");

		photo.Should().NotBeNull();
		photo!.Id.Should().Be(1);
	}

	[Fact]
	public async Task GetPhotoByPath_GivenBackslashesForForwardSlashStoredPath_ShouldFindIt()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 1));

		var photo = await sut.GetPhotoByPath(@"2008\10\22\photo.jpg");

		photo!.Id.Should().Be(1);
	}

	[Fact]
	public async Task GetPhotoByPath_GivenPathStoredWithBothSeparators_ShouldPreferTheExactMatch()
	{
		// An archive extended on both platforms can hold the same file under both forms.
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: @"2008\10\22\photo.jpg", id: 1),
			PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 2));

		(await sut.GetPhotoByPath("2008/10/22/photo.jpg"))!.Id.Should().Be(2);
		(await sut.GetPhotoByPath(@"2008\10\22\photo.jpg"))!.Id.Should().Be(1);
	}

	[Fact]
	public async Task GetPhotoByPath_GivenOtherSeparatorsForDeletedPhoto_ShouldReturnNull()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: @"2008\10\22\photo.jpg", id: 1) with { IsDeleted = true });

		(await sut.GetPhotoByPath("2008/10/22/photo.jpg")).Should().BeNull();
	}

	[Fact]
	public async Task GetPhotoByPath_GivenOtherFileInTheSameFolder_ShouldReturnNull()
	{
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: @"2008\10\22\photo.jpg", id: 1));

		(await sut.GetPhotoByPath("2008/10/22/other.jpg")).Should().BeNull();
	}

	[Fact]
	public async Task GetPhotoByPath_GivenNull_ShouldReturnNull()
	{
		// The MCP SDK binds a JSON null to the filePath of get_photo and view_photo.
		var sut = await DbServiceSetupWithPhotos(PhotoEntityFakes.CreateWithExifData(path: "2008/10/22/photo.jpg", id: 1));

		(await sut.GetPhotoByPath(null!)).Should().BeNull();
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

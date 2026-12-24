namespace PhotoCli.Tests.IntegrationTests.DbContext;

/// <summary>
/// Album lookups and the photos of an album: deleted rows are left out everywhere, and a photo matching several parts of an album configuration is returned once.
/// </summary>
public class AlbumLookupIntegrationTests : DbServiceIntegrationTestsBase
{
	#region Photos of an album

	[Fact]
	public async Task GetAlbumPhotosById_GivenPhotoMatchingPhotoIdsAndDateRange_ShouldReturnItOnce()
	{
		var photo = PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 1);
		var album = AlbumEntityFakes.WithConfigurationId(1, new AlbumConfiguration([1], new AlbumDateRange(new DateTime(2020, 6, 1), new DateTime(2020, 6, 30))));
		var sut = await DbServiceSetupWithPhotosAndAlbums([photo], [album]);

		var (status, photos) = await sut.GetAlbumPhotosById(1);

		status.Should().Be(AlbumPhotoResultStatus.Successful);
		Ids(photos).Should().Equal(1);
	}

	[Fact]
	public async Task GetAlbumPhotosById_GivenPhotoMatchingTwoAddressProperties_ShouldReturnItOnce()
	{
		// A single level address is also the formatted address.
		var photo = PhotoEntityFakes.WithReverseGeocodesAndId(["Italy"], 1);
		var album = AlbumEntityFakes.WithReverseGeocodeAndId(1, new AlbumReverseGeocode(ReverseGeocodeFormatted: "Italy", Address1: "Italy"));
		var sut = await DbServiceSetupWithPhotosAndAlbums([photo], [album]);

		var (_, photos) = await sut.GetAlbumPhotosById(1);

		Ids(photos).Should().Equal(1);
	}

	public static TheoryData<AlbumConfiguration> ConfigurationsMatchingBothPhotos = new()
	{
		new AlbumConfiguration([1, 2]),
		new AlbumConfiguration(DateRange: new AlbumDateRange(new DateTime(2020, 1, 1), new DateTime(2020, 12, 31))),
		new AlbumConfiguration(ReverseGeocode: new AlbumReverseGeocode(Address1: "Italy")),
	};

	[Theory]
	[MemberData(nameof(ConfigurationsMatchingBothPhotos))]
	public async Task GetAlbumPhotosById_GivenDeletedPhoto_ShouldLeaveItOut(AlbumConfiguration configuration)
	{
		var activePhoto = PhotoEntityFakes.CreateWithExifData(exifData: ExifDataFakes.WithReverseGeocodes(["Italy"]), id: 1) with { DateTaken = new DateTime(2020, 6, 1) };
		var deletedPhoto = PhotoEntityFakes.CreateWithExifData(exifData: ExifDataFakes.WithReverseGeocodes(["Italy"]), id: 2) with { DateTaken = new DateTime(2020, 7, 1), IsDeleted = true };
		var sut = await DbServiceSetupWithPhotosAndAlbums([activePhoto, deletedPhoto], [AlbumEntityFakes.WithConfigurationId(1, configuration)]);

		var (_, photos) = await sut.GetAlbumPhotosById(1);

		Ids(photos).Should().Equal(1);
	}

	[Fact]
	public async Task GetAlbumPhotosById_GivenPhotosAtTheRangeStartAndEndInstants_ShouldIncludeBoth()
	{
		var start = new DateTime(2020, 6, 1, 10, 0, 0);
		var end = new DateTime(2020, 6, 1, 18, 30, 15);
		var sut = await DbServiceSetupWithPhotosAndAlbums([
			PhotoEntityFakes.WithPhotoTakenDateAndId(start.AddSeconds(-1), 1),
			PhotoEntityFakes.WithPhotoTakenDateAndId(start, 2),
			PhotoEntityFakes.WithPhotoTakenDateAndId(end, 3),
			PhotoEntityFakes.WithPhotoTakenDateAndId(end.AddSeconds(1), 4),
		], [AlbumEntityFakes.WithDateRangeAndId(1, new AlbumDateRange(start, end))]);

		var (_, photos) = await sut.GetAlbumPhotosById(1);

		Ids(photos).Should().Equal(2, 3);
	}

	[Fact]
	public async Task GetAlbumPhotosById_GivenPhotosOfEveryPart_ShouldReturnThemInDateOrderWithUndatedOnesByTheirArchiveDate()
	{
		var undated = PhotoEntityFakes.WithoutPhotoTakenDateAndId(1) with { CreatedAt = new DateTime(2021, 1, 1) };
		var sut = await DbServiceSetupWithPhotosAndAlbums([
			undated,
			PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2022, 1, 1), 2),
			PhotoEntityFakes.CreateWithExifData(exifData: ExifDataFakes.WithReverseGeocodes(["Italy"]), id: 3) with { DateTaken = new DateTime(2020, 1, 1) },
		], [AlbumEntityFakes.WithConfigurationId(1, new AlbumConfiguration([1], new AlbumDateRange(new DateTime(2022, 1, 1), new DateTime(2022, 1, 1)), new AlbumReverseGeocode(Address1: "Italy")))]);

		var (_, photos) = await sut.GetAlbumPhotosById(1);

		Ids(photos).Should().Equal(3, 1, 2);
	}

	[Fact]
	public async Task GetAlbumPhotosByName_GivenDeletedPhoto_ShouldLeaveItOut()
	{
		var sut = await DbServiceSetupWithPhotosAndAlbums([PhotoEntityFakes.WithId(1), PhotoEntityFakes.Deleted(2)], [AlbumEntityFakes.WithPhotoIdsAndName("Album", [1, 2])]);

		var (_, photos) = await sut.GetAlbumPhotosByName("Album");

		Ids(photos).Should().Equal(1);
	}

	#endregion

	#region Deleted albums

	[Fact]
	public async Task GetAlbumById_GivenDeletedAlbum_ShouldReturnNull()
	{
		var album = AlbumEntityFakes.WithPhotoIdsAndId(1, [1]);
		album.IsDeleted = true;
		var sut = await DbServiceSetupWithAlbums([album]);

		(await sut.GetAlbumById(1)).Should().BeNull();
		(await sut.GetAlbumPhotosById(1)).Status.Should().Be(AlbumPhotoResultStatus.AlbumNotFound);
	}

	[Fact]
	public async Task GetAlbumByName_GivenDeletedAlbum_ShouldReturnNull()
	{
		var sut = await DbServiceSetupWithAlbums([AlbumEntityFakes.Deleted(1)]);

		(await sut.GetAlbumByName(AlbumNameFakes.Sample(1))).Should().BeNull();
		(await sut.GetAlbumPhotosByName(AlbumNameFakes.Sample(1))).Status.Should().Be(AlbumPhotoResultStatus.AlbumNotFound);
	}

	[Fact]
	public async Task GetAlbumByName_GivenDeletedAndActiveAlbumWithTheSameName_ShouldReturnTheActiveOne()
	{
		var deleted = AlbumEntityFakes.WithPhotoIdsAndName("Album", [1]);
		deleted.IsDeleted = true;
		var active = AlbumEntityFakes.WithPhotoIdsAndName("Album", [2]);
		var sut = await DbServiceSetupWithAlbums([deleted, active]);

		var album = await sut.GetAlbumByName("Album");

		album.Should().NotBeNull();
		album!.IsDeleted.Should().BeFalse();
		album.Configuration.Should().Be(active.Configuration);
	}

	#endregion

	#region Helpers

	private static IEnumerable<long> Ids(IEnumerable<PhotoEntity> photos) => photos.Select(p => p.Id);

	private static async Task<DbService> DbServiceSetupWithPhotosAndAlbums(PhotoEntity[] existingPhotos, AlbumEntity[] existingAlbums)
	{
		var (dbService, archiveDbContextProvider) = DbServiceSetup();
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(existingPhotos);
		await archiveDbContext.Albums.AddRangeAsync(existingAlbums);
		await archiveDbContext.SaveChangesAsync();
		return dbService;
	}

	#endregion
}

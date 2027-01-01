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

	/// <summary>SQLite takes at most 32766 parameters, fewer than the photos an album can have.</summary>
	[Fact]
	public async Task GetAlbumPhotosById_GivenMorePhotoIdsThanSqliteTakesParameters_ShouldReturnThePhotos()
	{
		var photo = PhotoEntityFakes.WithPhotoTakenDateAndId(new DateTime(2020, 6, 15), 39_999);
		var sut = await DbServiceSetupWithPhotosAndAlbums([photo], [AlbumEntityFakes.WithPhotoIdsAndId(1, Enumerable.Range(1, 40_000).Select(s => (long)s).ToList())]);

		var (_, photos) = await sut.GetAlbumPhotosById(1);

		Ids(photos).Should().Equal(39_999);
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

	#region Album names

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenSingleLevelAddress_ShouldCreateOneAlbumWithThatNameHoldingThePhotosOfBothLevels()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Italy"], 1), PhotoEntityFakes.WithReverseGeocodesAndId(["Italy", "Rome"], 2));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().BeEquivalentTo(["Italy", $"Italy{ToolOptionFakes.AddressSeparator}Rome", "Rome"]);
		// The formatted address of the single level address is the first level: the album of the first level holds its photos.
		ReverseGeocodeOf(albums.Single(a => a.Name == "Italy")).Should().Be(new AlbumReverseGeocode(Address1: "Italy"));
		Ids((await sut.GetAlbumPhotosByName("Italy")).Photos).Should().Equal(1, 2);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenSameValueOnTwoLevels_ShouldCreateOneAlbumWithThatName()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Singapore", "Singapore"], 1));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().BeEquivalentTo([$"Singapore{ToolOptionFakes.AddressSeparator}Singapore", "Singapore"]);
		ReverseGeocodeOf(albums.Single(a => a.Name == "Singapore")).Should().Be(new AlbumReverseGeocode(Address1: "Singapore"));
		Ids((await sut.GetAlbumPhotosByName("Singapore")).Photos).Should().Equal(1);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenSingleLevelAddressInALaterRun_ShouldListItInTheExistingAddressAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Italy", "Rome"], 1)));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Italy"], 2)))).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().BeEquivalentTo([$"Italy{ToolOptionFakes.AddressSeparator}Rome", "Italy", "Rome"]);
		var italy = albums.Single(a => a.Name == "Italy");
		ReverseGeocodeOf(italy).Should().Be(new AlbumReverseGeocode(Address1: "Italy"));
		italy.ModifiedAt.Should().BeNull();
		Ids((await sut.GetAlbumPhotosByName("Italy")).Photos).Should().Equal(1, 2);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenUserAlbumWithTheAddressName_ShouldKeepItAndNumberTheAddressAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var userAlbum = await AddAlbum(AlbumEntityFakes.WithPhotoIdsAndName("Italy", [99]), archiveDbContextProvider);
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Italy", "Rome"], 1));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().BeEquivalentTo(["Italy", $"Italy{ToolOptionFakes.AddressSeparator}Rome", "Rome", "Italy (2)"]);
		var italy = albums.Single(a => a.Name == "Italy");
		italy.Type.Should().Be(AlbumType.UserDefined);
		italy.Configuration.Should().Be(userAlbum.Configuration);
		ReverseGeocodeOf(albums.Single(a => a.Name == "Italy (2)")).Should().Be(new AlbumReverseGeocode(Address1: "Italy"));
		Ids((await sut.GetAlbumPhotosByName("Italy (2)")).Photos).Should().Equal(1);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenSameNameOnDifferentLevelsOfDifferentPhotos_ShouldCreateAnAlbumForEachPlace()
	{
		// Georgia the country and the US state: no photo has both, they are different places.
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia", "Tbilisi"], 1),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Atlanta"], 2));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia")).Should().Be(new AlbumReverseGeocode(Address1: "Georgia"));
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia (2)")).Should().Be(new AlbumReverseGeocode(Address2: "Georgia"));
		Ids((await sut.GetAlbumPhotosByName("Georgia")).Photos).Should().Equal(1);
		Ids((await sut.GetAlbumPhotosByName("Georgia (2)")).Photos).Should().Equal(2);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenAnotherPlaceWithTheNameOfAnAddressAlbumInALaterRun_ShouldNumberItsAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Atlanta"], 1)));
		var state = await sut.GetAlbumByName("Georgia");

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia", "Tbilisi"], 2)))).Should()
			.Be(AlbumResult.Successful);
		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia", "Batumi"], 3),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Savannah"], 4)))).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		var georgia = albums.Single(a => a.Name == "Georgia");
		georgia.Configuration.Should().Be(state!.Configuration);
		georgia.ModifiedAt.Should().BeNull();
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia (2)")).Should().Be(new AlbumReverseGeocode(Address1: "Georgia"));
		Ids((await sut.GetAlbumPhotosByName("Georgia")).Photos).Should().Equal(1, 4);
		Ids((await sut.GetAlbumPhotosByName("Georgia (2)")).Photos).Should().Equal(2, 3);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenSingleLevelAddressNamedLikeAnotherPlace_ShouldGiveItOneAlbumApartFromTheOtherPlace()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Atlanta"], 1)));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia"], 2)))).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia")).Should().Be(new AlbumReverseGeocode(Address2: "Georgia"));
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia (2)")).Should().Be(new AlbumReverseGeocode(Address1: "Georgia"));
		Ids((await sut.GetAlbumPhotosByName("Georgia")).Photos).Should().Equal(1);
		Ids((await sut.GetAlbumPhotosByName("Georgia (2)")).Photos).Should().Equal(2);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenAnotherPlaceUnderSeveralParents_ShouldNumberItsAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Country", "Springfield"], 1)));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Illinois", "Springfield"], 2),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Missouri", "Springfield"], 3)))).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		ReverseGeocodeOf(albums.Single(a => a.Name == "Springfield")).Should().Be(new AlbumReverseGeocode(Address2: "Springfield"));
		ReverseGeocodeOf(albums.Single(a => a.Name == "Springfield (2)")).Should().Be(new AlbumReverseGeocode(Address3: "Springfield"));
		Ids((await sut.GetAlbumPhotosByName("Springfield (2)")).Photos).Should().Equal(2, 3);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenNumberedNameAlreadyTaken_ShouldTakeTheNextFreeNumber()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await AddAlbum(AlbumEntityFakes.WithPhotoIdsAndName("Georgia (2)", [99]), archiveDbContextProvider);
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia", "Tbilisi"], 1),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Atlanta"], 2));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		ReverseGeocodeOf(albums.Single(a => a.Name == "Georgia (3)")).Should().Be(new AlbumReverseGeocode(Address2: "Georgia"));
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenTheNameUnderAnotherParentInALaterRun_ShouldNotNameTheSharedAlbumAfterTheFirstParent()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["Country", "Springfield"], 1)));
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Illinois", "Springfield"], 2)));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Missouri", "Springfield"], 3))))
			.Should().Be(AlbumResult.Successful);

		// An address album holds every photo with its name on its level, whatever the level above: its name can't claim one.
		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		var springfieldOnLevel3 = new AlbumReverseGeocode(Address3: "Springfield");
		var level3 = albums.Should().ContainSingle(a => ReverseGeocodeOf(a) == springfieldOnLevel3).Subject;
		level3.Name.Should().Be("Springfield (2)");
		Ids((await sut.GetAlbumPhotosById(level3.Id)).Photos).Should().Equal(2, 3);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenCityAndStateNamedLikeAVillageAbroadInOneRun_ShouldKeepTheVillageOutOfTheStateAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "New York", "New York"], 1),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United Kingdom", "England", "New York"], 2));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		await VerifyStateAndLevel3NewYorkAlbums(sut);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenVillageAbroadNamedLikeACityAndItsStateInALaterRun_ShouldKeepItOutOfTheStateAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "New York", "New York"], 1)));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United Kingdom", "England", "New York"], 2))))
			.Should().Be(AlbumResult.Successful);

		await VerifyStateAndLevel3NewYorkAlbums(sut);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenVillageAbroadArchivedWithoutAddressAlbums_ShouldStillKeepItOutOfTheStateAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		// Archived by a run without --auto-reverse-geocode-album: only the archive tells that the third level New York isn't only the city.
		await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United Kingdom", "England", "New York"], 2));

		(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "New York", "New York"], 1))))
			.Should().Be(AlbumResult.Successful);

		await VerifyStateAndLevel3NewYorkAlbums(sut);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenCityNamedLikeItsState_ShouldListItInTheStateAlbumWithoutAnotherAlbum()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		var photos = await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "New York", "New York"], 1),
			PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "New York", "Buffalo"], 2));

		(await sut.SaveReverseGeocodeAlbums(photos)).Should().Be(AlbumResult.Successful);

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().NotContain("New York (2)");
		ReverseGeocodeOf(albums.Single(a => a.Name == "New York")).Should().Be(new AlbumReverseGeocode(Address2: "New York"));
		Ids((await sut.GetAlbumPhotosByName("New York")).Photos).Should().Equal(1, 2);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenTheSamePhotosInOneRunOrInARunEach_ShouldCreateTheSameAlbums()
	{
		string[][] addresses =
		[
			["Italy"], ["Italy", "Rome"], ["Singapore"], ["Singapore", "Singapore"], ["United Kingdom", "England", "New York"], ["United States", "New York", "Buffalo"],
			["United States", "New York", "New York"], ["Georgia", "Tbilisi"], ["United States", "Georgia", "Atlanta"],
		];
		var photoIds = Enumerable.Range(1, addresses.Length).ToList();

		var oneRun = await AddressAlbumsAfterRuns(addresses, [photoIds]);
		var runEach = await AddressAlbumsAfterRuns(addresses, photoIds.Select(id => new List<int> { id }).ToList());
		var runEachInReverse = await AddressAlbumsAfterRuns(addresses, photoIds.AsEnumerable().Reverse().Select(id => new List<int> { id }).ToList());

		runEach.Should().BeEquivalentTo(oneRun);
		runEachInReverse.Should().BeEquivalentTo(oneRun);
	}

	[Fact]
	public async Task SaveReverseGeocodeAlbums_GivenDryRun_ShouldNotNumberAnAlbumForAnotherPlace()
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, PhotoEntityFakes.WithReverseGeocodesAndId(["United States", "Georgia", "Atlanta"], 1)));
		var albumNames = (await sut.GetAllAlbums()).Select(a => a.Name).ToList();

		// The photo isn't saved on a dry run either.
		(await sut.SaveReverseGeocodeAlbums([PhotoEntityFakes.WithReverseGeocodesAndId(["Georgia", "Tbilisi"], 2)], true)).Should().Be(AlbumResult.Successful);

		archiveDbContextProvider.CreateOrGetInstance().ChangeTracker.HasChanges().Should().BeFalse("a later SaveChanges of the same run would persist tracked albums");
		(await sut.GetAllAlbums()).Select(a => a.Name).Should().BeEquivalentTo(albumNames);
	}

	[Fact]
	public async Task GetAlbumByName_GivenAddressAndUserAlbumsWithTheSameNameOfAnEarlierVersion_ShouldPreferTheUserAlbum()
	{
		var sut = await DbServiceSetupWithAlbums([
			AlbumEntityFakes.WithReverseGeocodeAndName("Italy", new AlbumReverseGeocode(Address1: "Italy")),
			AlbumEntityFakes.WithPhotoIdsAndName("Italy", [1]),
		]);

		var album = await sut.GetAlbumByName("Italy");

		album!.Type.Should().Be(AlbumType.UserDefined);
	}

	[Fact]
	public async Task GetAlbumPhotosByName_GivenTwoAddressAlbumsWithTheSameNameOfAnEarlierVersion_ShouldReadTheOldestInsteadOfThrowing()
	{
		var sut = await DbServiceSetupWithPhotosAndAlbums([PhotoEntityFakes.WithReverseGeocodesAndId(["Italy"], 1), PhotoEntityFakes.WithReverseGeocodesAndId(["Italy", "Rome"], 2)], [
			AlbumEntityFakes.WithReverseGeocodeAndName("Italy", new AlbumReverseGeocode(ReverseGeocodeFormatted: "Italy")),
			AlbumEntityFakes.WithReverseGeocodeAndName("Italy", new AlbumReverseGeocode(Address1: "Italy")),
		]);

		var (status, photos) = await sut.GetAlbumPhotosByName("Italy");

		status.Should().Be(AlbumPhotoResultStatus.Successful);
		Ids(photos).Should().Equal(1);
	}

	[Fact]
	public async Task NewIndividualAlbum_GivenNameOfTwoAlbumsOfAnEarlierVersion_ShouldReturnAlbumExists()
	{
		var sut = await DbServiceSetupWithAlbums([
			AlbumEntityFakes.WithReverseGeocodeAndName("Italy", new AlbumReverseGeocode(ReverseGeocodeFormatted: "Italy")),
			AlbumEntityFakes.WithReverseGeocodeAndName("Italy", new AlbumReverseGeocode(Address1: "Italy")),
		]);

		(await sut.NewIndividualAlbum("Italy", [PhotoEntityFakes.WithId(1)])).Should().Be(AlbumResult.AlbumExists);
	}

	#endregion

	#region Helpers

	private static IEnumerable<long> Ids(IEnumerable<PhotoEntity> photos) => photos.Select(p => p.Id);

	private static AlbumReverseGeocode? ReverseGeocodeOf(AlbumEntity album) => JsonSerializer.Deserialize<AlbumConfiguration>(album.Configuration)!.ReverseGeocode;

	/// <summary>
	/// New York the state (photo 1) has an album of its own, the third level New York (the city, photo 1, and the English village, photo 2) another one.
	/// </summary>
	private static async Task VerifyStateAndLevel3NewYorkAlbums(DbService sut)
	{
		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		var (state, level3) = (new AlbumReverseGeocode(Address2: "New York"), new AlbumReverseGeocode(Address3: "New York"));
		var stateAlbum = albums.Should().ContainSingle(a => ReverseGeocodeOf(a) == state).Subject;
		var level3Album = albums.Should().ContainSingle(a => ReverseGeocodeOf(a) == level3).Subject;
		Ids((await sut.GetAlbumPhotosById(stateAlbum.Id)).Photos).Should().Equal(1);
		Ids((await sut.GetAlbumPhotosById(level3Album.Id)).Photos).Should().Equal(1, 2);
	}

	/// <summary>
	/// The albums after archiving the photos of each run in turn, by their configuration and photos: which album gets the plain name depends on the order.
	/// </summary>
	private static async Task<List<string>> AddressAlbumsAfterRuns(string[][] addresses, List<List<int>> runs)
	{
		var (sut, archiveDbContextProvider) = DbServiceSetup();
		foreach (var run in runs)
		{
			var photos = run.Select(id => PhotoEntityFakes.WithReverseGeocodesAndId(addresses[id - 1], id)).ToArray();
			(await sut.SaveReverseGeocodeAlbums(await AddPhotos(archiveDbContextProvider, photos))).Should().Be(AlbumResult.Successful);
		}

		var albums = await sut.GetAllAlbums();
		albums.Select(a => a.Name).Should().OnlyHaveUniqueItems();
		var configurationsAndPhotos = new List<string>();
		foreach (var album in albums)
		{
			configurationsAndPhotos.Add($"{album.Configuration}: {string.Join(", ", Ids((await sut.GetAlbumPhotosById(album.Id)).Photos).Order())}");
		}
		return configurationsAndPhotos;
	}

	private static async Task<List<PhotoEntity>> AddPhotos(ArchiveDbContextProvider archiveDbContextProvider, params PhotoEntity[] photos)
	{
		var archiveDbContext = archiveDbContextProvider.CreateOrGetInstance();
		await archiveDbContext.Photos.AddRangeAsync(photos);
		await archiveDbContext.SaveChangesAsync();
		return photos.ToList();
	}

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

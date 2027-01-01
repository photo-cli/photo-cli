using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace PhotoCli.Archive.Services.Implementations;

public class DbService : IDbService
{
	private readonly IArchiveDbContextProvider _archiveDbContextProvider;
	private readonly ILogger<DbService> _logger;
	private readonly ToolOptions _toolOptions;
	private readonly Statistics _statistics;
	private readonly IConsoleWriter _consoleWriter;

	private ArchiveDbContext _archiveDbContext => _archiveDbContextProvider.CreateOrGetInstance();

	public DbService(IArchiveDbContextProvider archiveDbContextProviderProvider, ToolOptions toolOptions, Statistics statistics, IConsoleWriter consoleWriter, ILogger<DbService> logger)
	{
		_archiveDbContextProvider = archiveDbContextProviderProvider;
		_toolOptions = toolOptions;
		_statistics = statistics;
		_consoleWriter = consoleWriter;
		_logger = logger;
	}

	public async Task<ArchiveResult> Archive(IEnumerable<Photo> photos, bool isDryRun = false)
	{
		const string progressName = "Archiving photos to SQLite";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var photoEntities = new List<PhotoEntity>();
			var newPhotoEntities = new List<PhotoEntity>();
			var photosToArchive = photos.ToList();
			// Nothing to look up on a dry run, so it doesn't create the database.
			var existingRecords = isDryRun ? [] : await GetRecordsBySlashPath(photosToArchive.Select(photo => photo.PhotoFile.TargetRelativePath).OfType<string>());
			foreach (var photo in photosToArchive)
			{
				var exifData = photo.ExifData;
				var takenDate = exifData?.TakenDate;
				var coordinate = exifData?.Coordinate;
				var reverseGeocodes = exifData?.ReverseGeocodes?.ToList();

				if (photo.PhotoFile.TargetRelativePath.IsMissing())
					throw new PhotoCliException($"Can't archive, {nameof(PhotoFile.TargetRelativePath)} is missing for {photo.PhotoFile.SourceFullPath}");

				// The file was missing in the archive folder and has been copied again: a second record would list the photo twice.
				if (existingRecords.TryGetValue(SlashPath(photo.PhotoFile.TargetRelativePath), out var existingRecord))
				{
					_logger.LogInformation("Photo already has a record in the archive database, keeping it: {Path}", existingRecord.Path);
					photoEntities.Add(existingRecord);
					continue;
				}

				var photoEntity = new PhotoEntity(photo.PhotoFile.TargetRelativePath, DateTime.Now, takenDate, exifData?.ReverseGeocodeFormatted, coordinate?.Latitude, coordinate?.Longitude, takenDate?.Year,
					takenDate?.Month, takenDate?.Day,
					takenDate?.Hour, takenDate?.Minute, takenDate?.Second, reverseGeocodes?.ElementAtOrDefault(0), reverseGeocodes?.ElementAtOrDefault(1), reverseGeocodes?.ElementAtOrDefault(2),
					reverseGeocodes?.ElementAtOrDefault(3), reverseGeocodes?.ElementAtOrDefault(4), reverseGeocodes?.ElementAtOrDefault(5), reverseGeocodes?.ElementAtOrDefault(6),
					reverseGeocodes?.ElementAtOrDefault(7), photo.PhotoFile.Sha1Hash);

				photoEntities.Add(photoEntity);
				newPhotoEntities.Add(photoEntity);
			}

			if (isDryRun)
			{
				// The unsaved photos (without ids) still go to the album steps, which skip saving on a dry run but report what they would do.
				_logger.LogInformation("On dry run, {PhotoCount} photos, changes are not persist on DB", photoEntities.Count);
				return new ArchiveResult(true, photoEntities);
			}

			_logger.LogInformation("Sending {PhotoCount} photos to DB", newPhotoEntities.Count);
			await _archiveDbContext.Photos.AddRangeAsync(newPhotoEntities);
			var affectedRows = await _archiveDbContext.SaveChangesAsync();

			if (newPhotoEntities.Count != affectedRows)
			{
				_logger.LogCritical("Mismatch between sent {PhotoCount} and {AffectedRows}", newPhotoEntities.Count, affectedRows);
				return new ArchiveResult(false, []);
			}
			_logger.LogInformation("Saved photos on database with {AffectedRows} records", affectedRows);
			return new ArchiveResult(true, photoEntities);
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	public async Task<AlbumResult> NewIndividualAlbum(string name, List<PhotoEntity> photos, bool isDryRun = false)
	{
		const string progressName = "Saving individual album";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var existingAlbum = await GetAlbumByName(name);
			if (existingAlbum != null)
				return AlbumResult.AlbumExists;
			var newPhotoIds = photos.Select(s => s.Id).ToList();
			if (newPhotoIds.Count == 0)
				return AlbumResult.NoPhotosToAddInAlbum;
			var configuration = new AlbumConfiguration(newPhotoIds);
			var albumResult = await SaveAlbum(name, configuration, isDryRun);
			return albumResult;
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	public async Task<AlbumResult> UpdateIndividualAlbum(int albumId, List<PhotoEntity> photos, bool isDryRun = false)
	{
		const string progressName = "Updating individual album";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var newPhotoIds = photos.Select(s => s.Id).ToList();
			if (newPhotoIds.Count == 0)
				return AlbumResult.NoPhotosToAddInAlbum;

			var existingAlbum = await GetAlbumById(albumId);
			if (existingAlbum == null)
				return AlbumResult.AlbumNotFound;

			if (!DeserializeConfiguration<AlbumConfiguration>(existingAlbum.Configuration, out var existingConfiguration))
				return AlbumResult.ExistingConfigurationNotInCorrectFormat;

			List<long> updatedPhotoIds;
			if (existingConfiguration.PhotoIds != null)
			{
				// Without the ids the album has: a photo whose lost file was archived again keeps its record.
				updatedPhotoIds = existingConfiguration.PhotoIds.Union(newPhotoIds).ToList();
			}
			else
			{
				updatedPhotoIds = newPhotoIds;
			}
			var updatedConfiguration = existingConfiguration with { PhotoIds = updatedPhotoIds };
			var albumResult = await UpdateAlbum(existingAlbum, updatedConfiguration, isDryRun);
			return albumResult;
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	public async Task<AlbumResult> NewDateRangeAlbum(string name, AlbumDateRange dateRangeSession, List<PhotoEntity> photos, bool isDryRun = false)
	{
		const string progressName = "Saving new date range album";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var photoIdsDontHaveTakenDate = photos.Where(w => w.DateTaken == null).Select(s => s.Id).ToList();
			var existingAlbum = await GetAlbumByName(name);
			if (existingAlbum != null)
				return AlbumResult.AlbumExists;
			AlbumConfiguration configuration;
			if (photoIdsDontHaveTakenDate.Any())
				configuration = new AlbumConfiguration(photoIdsDontHaveTakenDate, dateRangeSession);
			else
				configuration = new AlbumConfiguration(DateRange: dateRangeSession);
			var albumResult = await SaveAlbum(name, configuration, isDryRun);
			return albumResult;
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	public async Task<AlbumResult> UpdateDateRangeAlbum(int albumId, AlbumDateRange? dateRangeSession, List<PhotoEntity> photos, bool isDryRun = false)
	{
		const string progressName = "Updating date range album";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var photoIdsDontHaveTakenDate = photos.Where(w => w.DateTaken == null).Select(s => s.Id).ToList();
			var existingAlbum = await GetAlbumById(albumId);
			if (existingAlbum == null)
				return AlbumResult.AlbumNotFound;

			if (!DeserializeConfiguration<AlbumConfiguration>(existingAlbum.Configuration, out var existingConfiguration))
				return AlbumResult.ExistingConfigurationNotInCorrectFormat;

			AlbumDateRange? updatedDateRange;
			if (existingConfiguration.DateRange != null && dateRangeSession != null)
			{
				var olderStart = DateTimeHelper.GetEarliestDateTime(dateRangeSession.Start, existingConfiguration.DateRange.Start);
				var newerEnd = DateTimeHelper.GetLatestDateTime(dateRangeSession.End, existingConfiguration.DateRange.End);
				updatedDateRange = new AlbumDateRange(olderStart, newerEnd);
			}
			else
			{
				updatedDateRange = dateRangeSession;
			}

			List<long>? updatedPhotoIds;
			if (existingConfiguration.PhotoIds != null)
			{
				updatedPhotoIds = existingConfiguration.PhotoIds.Union(photoIdsDontHaveTakenDate).ToList();
			}
			else if (photoIdsDontHaveTakenDate.Count != 0)
			{
				updatedPhotoIds = photoIdsDontHaveTakenDate;
			}
			else
			{
				updatedPhotoIds = null;
			}

			var updatedConfiguration = new AlbumConfiguration(updatedPhotoIds, updatedDateRange);
			var albumResult = await UpdateAlbum(existingAlbum, updatedConfiguration, isDryRun);
			return albumResult;
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	public async Task<AlbumResult> SaveReverseGeocodeAlbums(List<PhotoEntity> photos, bool isDryRun = false)
	{
		const string progressName = "Saving reverse geocode albums";
		_consoleWriter.ProgressStart(progressName);
		try
		{
			var albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.ReverseGeocodeFormatted), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address1), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address2), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address3), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address4), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address5), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address6), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address7), isDryRun);
			if (albumResult != AlbumResult.Successful)
				return albumResult;

			albumResult = await ProcessAddress(photos, nameof(AlbumReverseGeocode.Address8), isDryRun);
			return albumResult;
		}
		finally
		{
			_consoleWriter.ProgressFinish(progressName);
		}
	}

	private async Task<AlbumResult> ProcessAddress(List<PhotoEntity> photos, string propertyName, bool isDryRun)
	{
		foreach (var addressPhotos in GroupByAddress(photos, propertyName))
		{
			var addressIndexValue = addressPhotos.Key;
			var query = $"SELECT * FROM Albums WHERE JSON_EXTRACT(Configuration, '$.ReverseGeocode.{propertyName}') = {{0}} AND IsDeleted = 0;";
			var existingAddressAlbums = await _archiveDbContext.Albums.FromSqlRaw(query, addressIndexValue).ToListAsync();

			if (existingAddressAlbums.Count > 0)
			{
				continue;
			}

			var levelAbove = await LevelAboveHoldingAllPhotos(addressPhotos, propertyName);
			if (levelAbove != null)
			{
				_logger.LogInformation("Address {Address} of {PropertyName} gets no album: every photo with it has it on {LevelAbove}, whose album holds them",
					addressIndexValue, propertyName, levelAbove);
				continue;
			}

			// Checked before the album reaches the change tracker: a later SaveChanges (the reverse geocode cache) would persist it.
			if (isDryRun)
			{
				_logger.LogInformation("On dry run, address album: {AlbumName} is not saved on DB", addressIndexValue);
				continue;
			}

			var albumAddress = new AlbumReverseGeocode();
			SetPropertyStringValue(albumAddress, propertyName, addressIndexValue);
			var albumConfiguration = SerializeConfiguration(new AlbumConfiguration(ReverseGeocode: albumAddress));
			var album = new AlbumEntity(await UniqueAddressAlbumName(addressIndexValue), AlbumType.ReverseGeocode, DateTime.Now)
			{
				Configuration = albumConfiguration,
			};
			await _archiveDbContext.Albums.AddAsync(album);
			var affectedRows = await _archiveDbContext.SaveChangesAsync();
			++_statistics.AutoAddressAlbumCreated;
			if (affectedRows != 1)
				return AlbumResult.DataInconsistency;
		}

		return AlbumResult.Successful;
	}

	/// <summary>
	/// Address levels of an album, from the formatted address down to the last level: the same property names on <see cref="AlbumReverseGeocode"/> and <see cref="PhotoEntity"/>.
	/// </summary>
	private static readonly string[] AddressPropertyNames =
	[
		nameof(AlbumReverseGeocode.ReverseGeocodeFormatted), nameof(AlbumReverseGeocode.Address1), nameof(AlbumReverseGeocode.Address2), nameof(AlbumReverseGeocode.Address3),
		nameof(AlbumReverseGeocode.Address4), nameof(AlbumReverseGeocode.Address5), nameof(AlbumReverseGeocode.Address6), nameof(AlbumReverseGeocode.Address7),
		nameof(AlbumReverseGeocode.Address8),
	];

	/// <summary>
	/// The level above an address level whose album holds every photo with the address, null when there is none. That's the case of the same place named on two
	/// levels: a single level address is also its formatted address, a city-state is its own region, a city lies in the state named after it. Every photo with the
	/// address, in this run and in the archive, must have it on the level above too; otherwise the level gets an album of its own (New York the state, and the third
	/// level New York that also holds a village in England). An album is never extended with another level, so a different place sharing the name never joins it.
	/// The answer depends only on the photos, not on how they were split into runs: once a photo has the address without the level above, it always has.
	/// </summary>
	private async Task<string?> LevelAboveHoldingAllPhotos(IGrouping<string, PhotoEntity> addressPhotos, string propertyName)
	{
		var address = addressPhotos.Key;
		foreach (var levelAbove in LevelsAbove(propertyName).Where(level => addressPhotos.All(photo => GetPropertyStringValueOrDefault(photo, level) == address)))
		{
			// The photos of the run are checked above: on a dry run they aren't saved.
			var archiveHasItWithoutLevelAbove = await _archiveDbContext.Photos.AnyAsync(p => !p.IsDeleted && EF.Property<string?>(p, propertyName) == address
				&& EF.Property<string?>(p, levelAbove) != address);
			if (!archiveHasItWithoutLevelAbove)
			{
				return levelAbove;
			}
		}

		return null;
	}

	/// <summary>
	/// The levels above an address level, which can hold its photos: the address levels before it. Every address level is above the formatted address, as the formatted
	/// address of a single level address is that address.
	/// </summary>
	private static IEnumerable<string> LevelsAbove(string propertyName)
	{
		var levelIndex = Array.IndexOf(AddressPropertyNames, propertyName);
		var addressLevels = AddressPropertyNames.Skip(1);
		return levelIndex == 0 ? addressLevels : addressLevels.Take(levelIndex - 1);
	}

	/// <summary>
	/// Name of a new address album, unique among the albums: the address, or when another album has that name (another place, a user defined album), the address
	/// followed by the first free number, "Georgia (2)". The name doesn't name a parent level: the album holds every photo with the address on its level, whatever
	/// the level above (Springfield in Illinois and in Missouri).
	/// </summary>
	private async Task<string> UniqueAddressAlbumName(string address)
	{
		if (!await AlbumNameExists(address))
		{
			return address;
		}

		var number = 2;
		while (await AlbumNameExists($"{address} ({number})"))
		{
			++number;
		}
		return $"{address} ({number})";
	}

	private Task<bool> AlbumNameExists(string name) => _archiveDbContext.Albums.AnyAsync(a => a.Name == name && !a.IsDeleted);

	public async Task<TResponse?> GetReverseGeocodeCache<TResponse>(ReverseGeocodeRequest request, ReverseGeocodeProvider provider)
	{
		var coordinate = request.Coordinate;
		var language = request.Language;

		// The cache has no unique index, and a request without a language matches every language: several rows can match. Prefer the requested language
		// (a request without a language prefers rows saved without one), then the newest row.
		var geocodeCacheEntity = await _archiveDbContext.ReverseGeocodeCache.FromSqlInterpolated(@$"
			SELECT * FROM ReverseGeocodeCache WHERE
			ROUND(Latitude, {_toolOptions.CoordinatePrecision}) = {coordinate.Latitude} AND
			ROUND(Longitude, {_toolOptions.CoordinatePrecision}) = {coordinate.Longitude} AND
			Provider = {provider} AND Precision = {_toolOptions.CoordinatePrecision} AND
			(
				{language} IS NULL
			    OR
			    Language = {language}
			)
		")
			.OrderByDescending(e => e.Language == language)
			.ThenByDescending(e => e.Id)
			.FirstOrDefaultAsync();

		return geocodeCacheEntity != null ? JsonSerializer.Deserialize<TResponse>(geocodeCacheEntity.Response) : default;
	}

	public async Task SaveReverseGeocodeCache<TResponse>(ReverseGeocodeRequest request, TResponse response, ReverseGeocodeProvider provider)
	{
		var serializedBytes = JsonSerializer.SerializeToUtf8Bytes(response);
		var reverseGeocodeCacheEntity = new ReverseGeocodeCacheEntity(provider, request.Coordinate.Latitude, request.Coordinate.Longitude, serializedBytes, _toolOptions.CoordinatePrecision, request.Language, DateTime.Now);
		_archiveDbContext.ReverseGeocodeCache.Add(reverseGeocodeCacheEntity);
		await _archiveDbContext.SaveChangesAsync();
	}

	public Task<AlbumEntity?> GetAlbumByName(string name)
	{
		// The albums this version creates have unique names, an archive written by an earlier version can have an address album named like another album:
		// the user's album first, then the oldest.
		return _archiveDbContext.Albums
			.Where(s => s.Name == name && !s.IsDeleted)
			.OrderBy(s => s.Type == AlbumType.UserDefined ? 0 : 1)
			.ThenBy(s => s.Id)
			.FirstOrDefaultAsync();
	}

	public Task<AlbumEntity?> GetAlbumById(int albumId)
	{
		return _archiveDbContext.Albums.SingleOrDefaultAsync(s => s.Id == albumId && !s.IsDeleted);
	}

	public Task<List<AlbumEntity>> GetAllAlbums()
	{
		return _archiveDbContext.Albums.Where(w => !w.IsDeleted).ToListAsync(); ;
	}

	public Task<int> TotalAlbumCount()
	{
		return _archiveDbContext.Albums.CountAsync(s => !s.IsDeleted);
	}

	public Task<long> TotalPhotoCount()
	{
		return _archiveDbContext.Photos.LongCountAsync(s => !s.IsDeleted);
	}

	public Task<long> TotalReverseGeocodeCacheCount()
	{
		return _archiveDbContext.ReverseGeocodeCache.LongCountAsync();
	}

	public async Task<AlbumPhotoResult> GetAlbumPhotosByName(string name, int? limit = null)
	{
		var album = await GetAlbumByName(name);
		if (album == null)
		{
			_logger.LogError("Album with name, {AlbumName} not found", name);
			return new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []);
		}

		return await GetAlbumPhotos(album, limit);
	}

	public async Task<AlbumPhotoResult> GetAlbumPhotosById(int albumId, int? limit = null)
	{
		var album = await GetAlbumById(albumId);
		if (album == null)
		{
			_logger.LogError("Album with id, {AlbumId} not found", albumId);
			return new AlbumPhotoResult(AlbumPhotoResultStatus.AlbumNotFound, []);
		}

		return await GetAlbumPhotos(album, limit);
	}

	private async Task<AlbumPhotoResult> GetAlbumPhotos(AlbumEntity album, int? limit)
	{
		if (!DeserializeConfiguration<AlbumConfiguration>(album.Configuration, out var configuration))
		{
			_logger.LogCritical("Album {AlbumId} ({AlbumName}) configuration is not a valid json, manually fix from history, configuration raw {Configuration}", album.Id, album.Name, album.Configuration);
			return new AlbumPhotoResult(AlbumPhotoResultStatus.ExistingConfigurationNotInCorrectFormat, []);
		}

		var albumPhotoFilter = AlbumPhotoFilter(configuration);
		if (albumPhotoFilter == null)
		{
			return new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, []);
		}

		var photos = await InDateOrder(_archiveDbContext.Photos.Where(p => !p.IsDeleted).Where(albumPhotoFilter), limit);
		return new AlbumPhotoResult(AlbumPhotoResultStatus.Successful, photos);
	}

	/// <summary>
	/// Filter of the photos of an album: those in its photo ids, in its date range (both instants included) or at one of its addresses. The parts are joined with OR
	/// in one query, so a photo matching several parts is read once. Null when the configuration has no part.
	/// </summary>
	private static Expression<Func<PhotoEntity, bool>>? AlbumPhotoFilter(AlbumConfiguration configuration)
	{
		var parts = new List<Expression<Func<PhotoEntity, bool>>>();
		if (configuration.PhotoIds != null)
		{
			var photoIds = configuration.PhotoIds;
			// One JSON array parameter: an album can have more photo ids than SQLite takes parameters (32766).
			parts.Add(p => EF.Parameter(photoIds).Contains(p.Id));
		}

		if (configuration.DateRange != null)
		{
			var (start, end) = (configuration.DateRange.Start, configuration.DateRange.End);
			parts.Add(p => p.DateTaken >= start && p.DateTaken <= end);
		}

		if (configuration.ReverseGeocode != null)
		{
			foreach (var (propertyName, value) in GetNonNullAlbumReverseGeocodeKeyValues(configuration.ReverseGeocode))
			{
				parts.Add(p => EF.Property<string?>(p, propertyName) == value);
			}
		}

		if (parts.Count == 0)
		{
			return null;
		}

		var photo = parts[0].Parameters[0];
		var anyPart = parts.Skip(1).Aggregate(parts[0].Body, (body, part) => Expression.OrElse(body, ReplacingExpressionVisitor.Replace(part.Parameters[0], photo, part.Body)));
		return Expression.Lambda<Func<PhotoEntity, bool>>(anyPart, photo);
	}

	/// <summary>
	/// Photos in the order they were taken, photos without a taken date by the date they were archived, and by id for equal dates so the order is stable.
	/// Ordered and limited in SQL: with a <paramref name="limit"/>, only the first photos leave the database. Null reads them all.
	/// </summary>
	private static async Task<List<PhotoEntity>> InDateOrder(IQueryable<PhotoEntity> query, int? limit)
	{
		// SQLite reads a negative LIMIT as no limit.
		if (limit <= 0)
		{
			return [];
		}
		var ordered = query.OrderBy(p => p.DateTaken ?? p.CreatedAt).ThenBy(p => p.Id);
		return await (limit == null ? ordered : ordered.Take(limit.Value)).ToListAsync();
	}

	public Task<List<PhotoEntity>> GetPhotosByDate(int? year, byte? month, byte? day, int? limit = null)
	{
		var query = _archiveDbContext.Photos.Where(w => !w.IsDeleted);

		if (year != null)
			query = query.Where(w => w.Year == year.Value);
		if (month != null)
			query = query.Where(w => w.Month == month.Value);
		if (day != null)
			query = query.Where(w => w.Day == day.Value);

		return limit == null ? query.ToListAsync() : InDateOrder(query, limit);
	}

	public Task<List<PhotoEntity>> GetPhotosByDateRange(DateTime? start, DateTime? end, int? limit = null)
	{
		var query = TakenBetween(_archiveDbContext.Photos.Where(p => !p.IsDeleted), start, end);
		return limit == null ? query.ToListAsync() : InDateOrder(query, limit);
	}

	/// <summary>
	/// Photos taken from <paramref name="start"/> to <paramref name="end"/>, both inclusive; a missing bound leaves that side open. An end date without a time of
	/// day covers that whole day, an end with a time of day is the last instant included.
	/// </summary>
	private static IQueryable<PhotoEntity> TakenBetween(IQueryable<PhotoEntity> query, DateTime? start, DateTime? end)
	{
		if (start.HasValue)
			query = query.Where(p => p.DateTaken >= start);

		if (end.HasValue)
		{
			// The last representable day has no next day to count back from.
			var lastIncluded = end.Value.TimeOfDay != TimeSpan.Zero ? end.Value
				: end.Value.Date == DateTime.MaxValue.Date ? DateTime.MaxValue
				: end.Value.AddDays(1).AddTicks(-1);
			query = query.Where(p => p.DateTaken <= lastIncluded);
		}

		return query;
	}

	private async Task<AlbumResult> SaveAlbum(string name, object configurationObject, bool isDryRun)
	{
		if (isDryRun)
		{
			_logger.LogInformation("On dry run, album: {AlbumName} are not saved on DB", name);
			return AlbumResult.Successful;
		}
		var configurationSerialized = SerializeConfiguration(configurationObject);
		var album = new AlbumEntity(name, AlbumType.UserDefined, DateTime.Now)
		{
			Configuration = configurationSerialized,
			History = new List<AlbumHistoryEntity>
			{
				new(configurationSerialized, DateTime.Now)
			},
		};
		await _archiveDbContext.Albums.AddAsync(album);
		var affectedRows = await _archiveDbContext.SaveChangesAsync();
		++_statistics.UserDefinedAlbumCreated;
		if (affectedRows != 2)
		{
			_logger.LogCritical("Doesn't able to persist album on database with {AffectedRows} records", affectedRows);
			return AlbumResult.DataInconsistency;
		}
		_logger.LogInformation("Saved album on database with {AffectedRows} records", affectedRows);
		return AlbumResult.Successful;
	}

	private async Task<AlbumResult> UpdateAlbum(AlbumEntity existingAlbum, object newConfiguration, bool isDryRun)
	{
		// The album is tracked, so it is left untouched on a dry run: a later SaveChanges (the reverse geocode cache) would persist any change.
		if (isDryRun)
		{
			_logger.LogInformation("On dry run, album: {AlbumName} is not updated on DB", existingAlbum.Name);
			return AlbumResult.Successful;
		}

		var updatedConfigurationSerialized = SerializeConfiguration(newConfiguration);
		existingAlbum.Configuration = updatedConfigurationSerialized;
		existingAlbum.ModifiedAt = DateTime.Now;
		existingAlbum.History = new List<AlbumHistoryEntity>
		{
			new(updatedConfigurationSerialized, DateTime.Now),
		};
		_archiveDbContext.Albums.Update(existingAlbum);

		var affectedRows = await _archiveDbContext.SaveChangesAsync();
		++_statistics.UserDefinedAlbumUpdated;
		if (affectedRows != 2)
		{
			_logger.LogCritical("Doesn't able to persist album on database with {AffectedRows} records", affectedRows);
			return AlbumResult.DataInconsistency;
		}
		_logger.LogInformation("Saved album on database with {AffectedRows} records", affectedRows);
		return AlbumResult.Successful;
	}

	private bool DeserializeConfiguration<T>(string serialized, [NotNullWhen(true)] out T? value)
	{
		try
		{
			var deserialize = JsonSerializer.Deserialize<T>(serialized);
			if (deserialize == null)
			{
				value = default!;
				return false;
			}
			value = deserialize;
			return true;
		}
		catch (JsonException jsonException)
		{
			_logger.LogCritical(jsonException, "Can't deserialize configuration with value {Configuration}", serialized);
			value = default;
			return false;
		}
	}

	private static string SerializeConfiguration(object configuration)
	{
		return JsonSerializer.Serialize(configuration, StaticOptions.AlbumConfigurationJsonSerializerOptions);
	}

	/// <summary>
	/// The photos at each address of an address level, photos without one are left out.
	/// </summary>
	private static List<IGrouping<string, PhotoEntity>> GroupByAddress(List<PhotoEntity> photos, string propertyName)
	{
		return photos
			.GroupBy(photo => GetPropertyStringValueOrDefault(photo, propertyName))
			.Where(w => w.Key.IsPresent())
			.ToList()!;
	}

	public async Task<List<PhotoEntity>> SearchPhotos(DateTime? start, DateTime? end, string? location, int limit)
	{
		// SQLite reads a negative LIMIT as no limit.
		if (limit <= 0)
		{
			return [];
		}

		var query = TakenBetween(_archiveDbContext.Photos.Where(p => !p.IsDeleted), start, end);

		if (!string.IsNullOrWhiteSpace(location))
		{
			// The text is matched literally (its LIKE wildcards are escaped). SQLite's LIKE ignores the case of ASCII letters only.
			var pattern = $"%{EscapeLikePattern(location)}%";
			query = query.Where(p => p.ReverseGeocodeFormatted != null && EF.Functions.Like(p.ReverseGeocodeFormatted, pattern, LikeEscapeCharacter));
		}

		return await query
			.OrderByDescending(p => p.DateTaken)
			.ThenByDescending(p => p.Id)
			.Take(limit)
			.ToListAsync();
	}

	private const string LikeEscapeCharacter = "\\";

	private static string EscapeLikePattern(string text) =>
		text.Replace(LikeEscapeCharacter, LikeEscapeCharacter + LikeEscapeCharacter).Replace("%", LikeEscapeCharacter + "%").Replace("_", LikeEscapeCharacter + "_");

	public async Task<PhotoEntity?> GetPhotoByPath(string filePath)
	{
		// The MCP SDK binds a JSON null to a non-nullable string argument.
		if (filePath == null)
		{
			return null;
		}

		// '\' and '/' are both separators, as for ArchivePathResolver: an archive created on Windows stores backslashes, a client elsewhere writes slashes.
		string[] paths = [filePath, filePath.Replace('\\', '/'), filePath.Replace('/', '\\')];
		return await _archiveDbContext.Photos
			.Where(p => paths.Contains(p.Path) && !p.IsDeleted)
			.OrderBy(p => p.Path == filePath ? 0 : 1)
			.ThenBy(p => p.Id)
			.FirstOrDefaultAsync();
	}

	public async Task<HashSet<string>> GetArchivedPhotoPaths(IReadOnlyCollection<string> filePaths)
	{
		// Compared with slashes only, so a path is found whichever separator it was stored with.
		var givenPathsBySlashPath = filePaths.ToLookup(SlashPath);
		var archivedPaths = new HashSet<string>();

		// In chunks: every path is a SQL parameter (twice, one per separator), and SQLite limits their number.
		foreach (var slashPaths in givenPathsBySlashPath.Select(paths => paths.Key).Chunk(ArchivedPhotoPathChunkSize))
		{
			var pathsToFind = WithBothSeparators(slashPaths);
			var foundPaths = await _archiveDbContext.Photos.Where(p => pathsToFind.Contains(p.Path)).Select(p => p.Path).ToListAsync();
			foreach (var foundPath in foundPaths)
			{
				archivedPaths.UnionWith(givenPathsBySlashPath[SlashPath(foundPath)]);
			}
		}

		return archivedPaths;
	}

	/// <summary>The records of the photos that aren't marked deleted, by their path with slashes; the first one when an earlier version added several.</summary>
	private async Task<Dictionary<string, PhotoEntity>> GetRecordsBySlashPath(IEnumerable<string> filePaths)
	{
		var records = new Dictionary<string, PhotoEntity>();
		foreach (var slashPaths in filePaths.Select(SlashPath).Distinct().Chunk(ArchivedPhotoPathChunkSize))
		{
			var pathsToFind = WithBothSeparators(slashPaths);
			foreach (var photo in await _archiveDbContext.Photos.Where(p => pathsToFind.Contains(p.Path) && !p.IsDeleted).OrderBy(p => p.Id).ToListAsync())
			{
				records.TryAdd(SlashPath(photo.Path), photo);
			}
		}
		return records;
	}

	private static string SlashPath(string path) => path.Replace('\\', '/');

	private static List<string> WithBothSeparators(IReadOnlyCollection<string> slashPaths) =>
		slashPaths.Concat(slashPaths.Select(path => path.Replace('/', '\\'))).Distinct().ToList();

	private const int ArchivedPhotoPathChunkSize = 500;

	public async Task<List<PhotoStatisticsRow>> GetPhotoStatistics(string groupBy)
	{
		// Null-safe for other callers: get_statistics checks the value first, so it never passes on the JSON null an MCP client can send.
		var lowerGroup = groupBy?.Trim().ToLowerInvariant();

		if (lowerGroup == "year")
		{
			var rows = await _archiveDbContext.Photos
				.Where(p => !p.IsDeleted && p.Year != null)
				.GroupBy(p => p.Year)
				.Select(g => new { Year = g.Key, Count = g.Count() })
				.OrderBy(r => r.Year)
				.ToListAsync();
			return rows.Select(r => new PhotoStatisticsRow(r.Year, null, null, r.Count)).ToList();
		}

		if (lowerGroup == "month")
		{
			var rows = await _archiveDbContext.Photos
				.Where(p => !p.IsDeleted && p.Year != null && p.Month != null)
				.GroupBy(p => new { p.Year, p.Month })
				.Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
				.OrderBy(r => r.Year).ThenBy(r => r.Month)
				.ToListAsync();
			return rows.Select(r => new PhotoStatisticsRow(r.Year, r.Month, null, r.Count)).ToList();
		}

		Expression<Func<PhotoEntity, string?>>? addressSelector = lowerGroup switch
		{
			"location" or "address1" => p => p.Address1,
			"address2" => p => p.Address2,
			"address3" => p => p.Address3,
			"address4" => p => p.Address4,
			_ => null,
		};

		if (addressSelector != null)
		{
			// Grouped and counted in SQL: only one row per address leaves the database.
			var rows = await _archiveDbContext.Photos
				.Where(p => !p.IsDeleted)
				.Select(addressSelector)
				.Where(address => address != null && address != "")
				.GroupBy(address => address)
				.Select(g => new { Address = g.Key, Count = g.Count() })
				.OrderByDescending(r => r.Count).ThenBy(r => r.Address)
				.ToListAsync();
			return rows.Select(r => new PhotoStatisticsRow(null, null, r.Address, r.Count)).ToList();
		}

		return [];
	}

	public async Task<List<PhotoNearLocationResult>> FindPhotosNearLocation(double latitude, double longitude, double radiusKm, int limit)
	{
		// SQLite refuses a NaN parameter, and a center that is not finite makes every distance NaN; a negative radius contains no photo.
		if (limit <= 0 || !(radiusKm >= 0) || !double.IsFinite(latitude) || !double.IsFinite(longitude))
		{
			return [];
		}

		// SQL keeps the photos inside the bounding box of the circle, then the exact distance decides. The box is a meter wider than the radius, as the
		// distance is rounded to meters before it is compared.
		var (minLatitude, maxLatitude, minLongitude, maxLongitude) = GeoMath.BoundingBox(latitude, longitude, radiusKm + 0.001);
		var query = _archiveDbContext.Photos
			.Where(p => !p.IsDeleted && p.Latitude != null && p.Longitude != null && p.Latitude >= minLatitude && p.Latitude <= maxLatitude);
		// The box is clamped to -180..180: when it reaches either end the circle may cross the antimeridian, so longitude isn't filtered then.
		if (minLongitude > -180 && maxLongitude < 180)
		{
			query = query.Where(p => p.Longitude >= minLongitude && p.Longitude <= maxLongitude);
		}

		// Only the nearest `limit` photos are kept while reading, so memory doesn't grow with the number of photos in the area. The queue starts empty and grows
		// with the photos found, not with the limit. Photos at the same distance are ordered by path ordinally, the same way whatever the culture of the host.
		var nearestFirst = Comparer<(double DistanceKm, string Path)>.Create((a, b) =>
		{
			var byDistance = a.DistanceKm.CompareTo(b.DistanceKm);
			return byDistance != 0 ? byDistance : string.CompareOrdinal(a.Path, b.Path);
		});
		var farthestFirst = Comparer<(double DistanceKm, string Path)>.Create((a, b) => nearestFirst.Compare(b, a));
		var nearest = new PriorityQueue<PhotoNearLocationResult, (double DistanceKm, string Path)>(farthestFirst);
		var candidates = query.Select(p => new { p.Path, p.DateTaken, p.Latitude, p.Longitude, p.ReverseGeocodeFormatted }).AsAsyncEnumerable();
		await foreach (var photo in candidates)
		{
			var distanceKm = Math.Round(GeoMath.HaversineKm(latitude, longitude, photo.Latitude!.Value, photo.Longitude!.Value), 3);
			if (distanceKm > radiusKm)
			{
				continue;
			}
			nearest.Enqueue(new PhotoNearLocationResult(photo.Path, photo.DateTaken, photo.ReverseGeocodeFormatted, distanceKm), (distanceKm, photo.Path));
			if (nearest.Count > limit)
			{
				nearest.Dequeue();
			}
		}

		return nearest.UnorderedItems
			.OrderBy(item => item.Priority, nearestFirst)
			.Select(item => item.Element)
			.ToList();
	}

	private static string? GetPropertyStringValueOrDefault(PhotoEntity photo, string propertyName)
	{
		var property = typeof(PhotoEntity).GetProperty(propertyName);
		if (property == null)
			throw new Exception($"property {propertyName} not able to get");
		return property.GetValue(photo)?.ToString();
	}

	private static void SetPropertyStringValue(AlbumReverseGeocode albumReverseGeocode, string propertyName, string propertyValue)
	{
		var property = typeof(AlbumReverseGeocode).GetProperty(propertyName);
		if (property == null)
			throw new Exception($"property {propertyName} not able to set with value {propertyValue}");
		property.SetValue(albumReverseGeocode, propertyValue);
	}

	private static Dictionary<string, string> GetNonNullAlbumReverseGeocodeKeyValues(AlbumReverseGeocode albumReverseGeocode)
	{
		var nonNullProperties = new Dictionary<string, string>();
		var properties = typeof(AlbumReverseGeocode).GetProperties();
		foreach (var property in properties)
		{
			if (property.GetValue(albumReverseGeocode) is string value)
				nonNullProperties[property.Name] = value;
		}
		return nonNullProperties;
	}
}

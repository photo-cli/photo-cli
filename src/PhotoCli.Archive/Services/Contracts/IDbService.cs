namespace PhotoCli.Archive.Services.Contracts;

public interface IDbService
{
	Task<ArchiveResult> Archive(IEnumerable<Photo> photos, bool isDryRun = false);
	Task<AlbumResult> NewIndividualAlbum(string name, List<PhotoEntity> photos, bool isDryRun = false);
	Task<AlbumResult> UpdateIndividualAlbum(int albumId, List<PhotoEntity> photos, bool isDryRun = false);
	Task<AlbumResult> NewDateRangeAlbum(string name, AlbumDateRange dateRangeSession, List<PhotoEntity> photos, bool isDryRun = false);
	Task<AlbumResult> UpdateDateRangeAlbum(int albumId, AlbumDateRange dateRangeSession, List<PhotoEntity> photos, bool isDryRun = false);
	Task<AlbumResult> SaveReverseGeocodeAlbums(List<PhotoEntity> photos, bool isDryRun = false);
	Task<TResponse?> GetReverseGeocodeCache<TResponse>(ReverseGeocodeRequest request, ReverseGeocodeProvider provider);
	Task SaveReverseGeocodeCache<TResponse>(ReverseGeocodeRequest request, TResponse response, ReverseGeocodeProvider provider);

	/// <summary>Photos of an album, each once, in date order (see <see cref="GetPhotosByDate"/>).</summary>
	/// <param name="albumId">Id of the album.</param>
	/// <param name="limit">Most photos to read, the first ones in date order; null reads them all.</param>
	Task<AlbumPhotoResult> GetAlbumPhotosById(int albumId, int? limit = null);

	/// <summary>Photos of an album, each once, in date order (see <see cref="GetPhotosByDate"/>).</summary>
	/// <param name="name">Name of the album.</param>
	/// <param name="limit">Most photos to read, the first ones in date order; null reads them all.</param>
	Task<AlbumPhotoResult> GetAlbumPhotosByName(string name, int? limit = null);

	/// <summary>Photos taken in a year, month and day; a null part matches any.</summary>
	/// <param name="year">Year taken, any when null.</param>
	/// <param name="month">Month taken, any when null.</param>
	/// <param name="day">Day taken, any when null.</param>
	/// <param name="limit">
	/// Most photos to read: the first ones in date order (by taken date, photos without one by the date they were archived, then by id), so a caller showing
	/// a few photos doesn't load the whole archive. Null reads every matching photo, in no particular order.
	/// </param>
	Task<List<PhotoEntity>> GetPhotosByDate(int? year, byte? month, byte? day, int? limit = null);

	/// <summary>Photos taken from <paramref name="start"/> to <paramref name="end"/>, both inclusive; an end date without a time of day covers that whole day.</summary>
	/// <param name="start">First instant, open when null.</param>
	/// <param name="end">Last day or instant, open when null.</param>
	/// <param name="limit">Most photos to read, as for <see cref="GetPhotosByDate"/>.</param>
	Task<List<PhotoEntity>> GetPhotosByDateRange(DateTime? start, DateTime? end, int? limit = null);

	Task<AlbumEntity?> GetAlbumByName(string name);
	Task<AlbumEntity?> GetAlbumById(int albumId);
	Task<List<AlbumEntity>> GetAllAlbums();
	Task<int> TotalAlbumCount();
	Task<long> TotalPhotoCount();
	Task<long> TotalReverseGeocodeCacheCount();
	Task<List<PhotoEntity>> SearchPhotos(DateTime? start, DateTime? end, string? location, int limit);

	/// <summary>
	/// The photo at a path relative to the archive folder, as the list tools return it. '\' and '/' are both separators, as for <see cref="IArchivePathResolver"/>:
	/// a path stored with backslashes by Windows is also found written with slashes, and the other way around; the exact form is preferred when both are stored.
	/// </summary>
	/// <param name="filePath">Relative path of the photo, null finds no photo.</param>
	Task<PhotoEntity?> GetPhotoByPath(string filePath);

	/// <summary>
	/// The paths among <paramref name="filePaths"/> (relative to the archive folder) that the archive has a photo for, deleted photos included. '\' and '/' are both
	/// separators, as for <see cref="GetPhotoByPath"/>. Tells a photo file already in the archive folder with its record from one without it (a run that stopped
	/// between copying and saving).
	/// </summary>
	/// <param name="filePaths">Relative paths to look for.</param>
	/// <returns>The paths found, written as they were given.</returns>
	Task<HashSet<string>> GetArchivedPhotoPaths(IReadOnlyCollection<string> filePaths);

	Task<List<PhotoStatisticsRow>> GetPhotoStatistics(string groupBy);
	Task<List<PhotoNearLocationResult>> FindPhotosNearLocation(double latitude, double longitude, double radiusKm, int limit);
}

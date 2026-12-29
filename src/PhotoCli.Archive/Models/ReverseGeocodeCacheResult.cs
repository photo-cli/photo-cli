namespace PhotoCli.Archive.Models;

public record ReverseGeocodeCacheResult<T>(bool CacheHit, T? Result);

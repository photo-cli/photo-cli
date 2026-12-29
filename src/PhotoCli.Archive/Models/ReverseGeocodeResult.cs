namespace PhotoCli.Archive.Models;

public record ReverseGeocodeResult(IReadOnlyCollection<Photo> Photos, bool AllPhotosHasReverseGeocodedAsRequested);

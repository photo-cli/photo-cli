namespace PhotoCli.Archive.Models;

public record ReverseGeocodeAddressResult(IEnumerable<string> AddressList, bool AllPhotosHasReverseGeocodedAsRequested);

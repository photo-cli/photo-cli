namespace PhotoCli.Archive.Models;

public record PhotoNearLocationResult(string Path, DateTime? DateTaken, string? ReverseGeocodeFormatted, double DistanceKm);

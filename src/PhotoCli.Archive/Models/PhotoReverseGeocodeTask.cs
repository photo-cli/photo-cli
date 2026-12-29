namespace PhotoCli.Archive.Models;

public record PhotoReverseGeocodeTask(Photo Photo, Task<ReverseGeocodeAddressResult> ReverseGeocodeTask);

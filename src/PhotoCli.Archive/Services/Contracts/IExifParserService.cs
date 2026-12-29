namespace PhotoCli.Archive.Services.Contracts;

public interface IExifParserService
{
	ExifData? Parse(string filePath, bool parseDateTime, bool parseCoordinate);
}

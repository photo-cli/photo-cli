namespace PhotoCli.Archive.Services.Contracts;

public interface IExifDataAppenderService
{
	ExifDataResult ExtractExifData(IReadOnlyCollection<Photo> photos);
}

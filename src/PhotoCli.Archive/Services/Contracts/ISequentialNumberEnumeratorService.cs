namespace PhotoCli.Archive.Services.Contracts;

public interface ISequentialNumberEnumeratorService
{
	IEnumerable<string> NumberIterator(int toNumerateCount, NumberNamingTextStyle numberNamingTextStyle);
}

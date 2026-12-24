namespace PhotoCli.Archive.Services.Contracts;

public interface IArchiveDbContextProvider
{
	ArchiveDbContext CreateOrGetInstance();
}

namespace PhotoCli.Archive.Services.Implementations;

public class McpArchiveDbContextProvider(ArchiveDbContext context) : IArchiveDbContextProvider
{
	public ArchiveDbContext CreateOrGetInstance() => context;
}

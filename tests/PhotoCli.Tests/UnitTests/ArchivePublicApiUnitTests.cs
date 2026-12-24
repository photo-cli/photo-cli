namespace PhotoCli.Tests.UnitTests;

public class ArchivePublicApiUnitTests
{
	/// <summary>
	/// Applications that read an archive compile against PhotoCli.Archive from a checkout of this repository: they implement <see cref="IDbService"/>, construct
	/// <see cref="ArchivePathResolver"/>, call <see cref="ServiceCollectionExtensions.AddArchiveReadServices"/>, switch on the status enums and more. A change of this
	/// surface breaks them, so it must be a conscious change: the approved file shows it in the diff. The migrations are left out, the schema tests cover them.
	/// </summary>
	[Fact]
	public void PublicApi_ShouldMatchTheApprovedSurface()
	{
		var publicApi = PublicApiText.Generate(typeof(DbService).Assembly, type => type.Namespace != "PhotoCli.Archive.Migrations");

		ApprovedFile.Verify("PhotoCli.Archive.PublicApi.approved.txt", publicApi);
	}
}

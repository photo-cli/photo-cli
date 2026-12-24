namespace PhotoCli.Tests.UnitTests.Services;

public class ArchivePathResolverUnitTests
{
	private static readonly string ArchiveRoot = MockFileSystemHelper.Path("/archive");

	private readonly ArchivePathResolver _sut = new(new MockFileSystem(), new ArchiveDatabaseOptions(ArchiveRoot));

	[Fact]
	public void Resolve_GivenPathInsideArchive_ShouldReturnFullPath()
	{
		_sut.Resolve("2020/06/15/photo.jpg").Should().Be(MockFileSystemHelper.Combine("/archive", "2020", "06", "15", "photo.jpg"));
	}

	[Theory]
	[InlineData("../outside.jpg")]
	[InlineData("2020/../../outside.jpg")]
	[InlineData("")]
	public void Resolve_GivenPathEscapingArchive_ShouldReturnNull(string relativePath)
	{
		_sut.Resolve(relativePath).Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenRootedPath_ShouldReturnNull()
	{
		_sut.Resolve(MockFileSystemHelper.Path("/etc/passwd")).Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenSiblingFolderWithSamePrefix_ShouldReturnNull()
	{
		_sut.Resolve("../archive-other/photo.jpg").Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenNoArchiveFolder_ShouldReturnNull()
	{
		var sut = new ArchivePathResolver(new MockFileSystem(), new ArchiveDatabaseOptions(string.Empty));

		sut.HasArchiveRoot.Should().BeFalse();
		sut.Resolve("photo.jpg").Should().BeNull();
	}
}

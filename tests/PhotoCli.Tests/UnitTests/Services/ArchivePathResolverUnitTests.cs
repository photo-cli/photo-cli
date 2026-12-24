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

	[Fact]
	public void Resolve_GivenWindowsSeparators_ShouldResolveToTheNestedFile()
	{
		// An archive created on Windows stores its photo paths with backslashes.
		_sut.Resolve(@"2008\10\22\photo.jpg").Should().Be(MockFileSystemHelper.Combine("/archive", "2008", "10", "22", "photo.jpg"));
	}

	[Fact]
	public void Resolve_GivenMixedSeparators_ShouldResolveToTheNestedFile()
	{
		_sut.Resolve(@"2008/10\22/photo.jpg").Should().Be(MockFileSystemHelper.Combine("/archive", "2008", "10", "22", "photo.jpg"));
	}

	[Theory]
	[InlineData(@"..\outside.jpg")]
	[InlineData(@"..\..\etc\passwd")]
	[InlineData(@"2020\..\..\outside.jpg")]
	[InlineData(@"2020/..\..\outside.jpg")]
	[InlineData(@"..\archive-other\photo.jpg")]
	[InlineData(@"\etc\passwd")]
	[InlineData(@"\\server\share\photo.jpg")]
	public void Resolve_GivenWindowsSeparatorsEscapingArchive_ShouldReturnNull(string relativePath)
	{
		_sut.Resolve(relativePath).Should().BeNull();
	}

	[Theory]
	[InlineData("a\0b.jpg")]
	[InlineData("2020/\0/photo.jpg")]
	[InlineData("\0")]
	public void Resolve_GivenNullCharacter_ShouldReturnNullWithoutThrowing(string relativePath)
	{
		_sut.Resolve(relativePath).Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenNullCharacterOnTheRealFileSystem_ShouldReturnNullWithoutThrowing()
	{
		var sut = new ArchivePathResolver(new System.IO.Abstractions.FileSystem(), new ArchiveDatabaseOptions(Path.GetTempPath()));

		sut.Resolve("a\0b.jpg").Should().BeNull();
	}

	[Theory]
	[InlineData(".")]
	[InlineData("./")]
	[InlineData("2020/..")]
	[InlineData(@"2020\..\")]
	public void Resolve_GivenPathOfTheArchiveFolderItself_ShouldReturnNull(string relativePath)
	{
		_sut.Resolve(relativePath).Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenDotSegmentsStayingInside_ShouldResolve()
	{
		_sut.Resolve("2020/../2021/./photo.jpg").Should().Be(MockFileSystemHelper.Combine("/archive", "2021", "photo.jpg"));
	}

	[Fact]
	public void Resolve_GivenArchiveRootWithTrailingSeparator_ShouldResolve()
	{
		var sut = new ArchivePathResolver(new MockFileSystem(), new ArchiveDatabaseOptions(MockFileSystemHelper.Path("/archive/")));

		sut.Resolve("2020/photo.jpg").Should().Be(MockFileSystemHelper.Combine("/archive", "2020", "photo.jpg"));
		sut.Resolve("../archive-other/photo.jpg").Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenRelativeArchiveRoot_ShouldResolveAgainstTheCurrentDirectory()
	{
		var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>(), MockFileSystemHelper.Path("/home/user"));
		var sut = new ArchivePathResolver(fileSystem, new ArchiveDatabaseOptions("archive"));

		sut.Resolve("2020/photo.jpg").Should().Be(MockFileSystemHelper.Combine("/home/user", "archive", "2020", "photo.jpg"));
		sut.Resolve("../photo.jpg").Should().BeNull();
	}
}

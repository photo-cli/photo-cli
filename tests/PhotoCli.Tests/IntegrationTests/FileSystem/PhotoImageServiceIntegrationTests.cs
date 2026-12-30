using ImageMagick;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PhotoCli.Tests.IntegrationTests.FileSystem;

public class PhotoImageServiceIntegrationTests : IDisposable
{
	private const int JpegQuality = 80;

	// Directly in the temp folder: Dispose deletes it, and nothing is left behind.
	private readonly string _folder = Path.Combine(Path.GetTempPath(), $"photo-cli-image-tests-{Guid.NewGuid():N}");

	public PhotoImageServiceIntegrationTests()
	{
		Directory.CreateDirectory(_folder);
	}

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		Directory.Delete(_folder, true);
	}

	[Fact]
	public async Task LoadAndResize_GivenArchiveCreatedOnWindows_ShouldRenderEveryPhoto()
	{
		// The Windows archive stores its photo paths with backslashes (2008\10\22\...): they must resolve on every operating system.
		CopyFolder(Path.Combine("TestImages", "ArchiveWindows"), _folder);
		await using var serviceProvider = new ServiceCollection().AddLogging().AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), readOnly: true).BuildServiceProvider();
		await using var scope = serviceProvider.CreateAsyncScope();
		var paths = await scope.ServiceProvider.GetRequiredService<ArchiveDbContext>().Photos.Select(p => p.Path).ToListAsync();
		var archivePathResolver = scope.ServiceProvider.GetRequiredService<IArchivePathResolver>();
		var sut = scope.ServiceProvider.GetRequiredService<IPhotoImageService>();

		paths.Should().HaveCount(16).And.Contain(path => path.Contains('\\'));
		using (new AssertionScope())
		{
			foreach (var path in paths)
			{
				File.Exists(archivePathResolver.Resolve(path)).Should().BeTrue(path);
				var result = await sut.LoadAndResize(path, 320, JpegQuality);
				result.Status.Should().Be(PhotoImageStatus.Successful, $"{path}: {result.ErrorMessage}");
				result.MimeType.Should().Be("image/jpeg");
				using var output = new MagickImage(result.Bytes!);
				Math.Max(output.Width, output.Height).Should().BeLessThanOrEqualTo(320, path);
			}
		}
	}

	[Fact]
	public async Task LoadAndCropSquare_GivenArchiveCreatedOnWindows_ShouldRenderThePhoto()
	{
		CopyFolder(Path.Combine("TestImages", "ArchiveWindows"), _folder);
		await using var serviceProvider = new ServiceCollection().AddLogging().AddArchiveReadServices(new ArchiveDatabaseOptions(_folder), readOnly: true).BuildServiceProvider();
		var sut = serviceProvider.GetRequiredService<IPhotoImageService>();

		var result = await sut.LoadAndCropSquare(@"2008\10\22\2008.10.22_16.29.49-629b0b141634d6c0906e49af448bec8d755ba32c.jpg", 120, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(120);
		output.Height.Should().Be(120);
	}

	[Fact]
	public async Task LoadAndResize_GivenPathWithNullCharacter_ShouldReturnOutsideArchiveWithoutThrowing()
	{
		// On the real file system GetFullPath throws for a NUL character, before the image is read.
		var sut = new PhotoImageService(new System.IO.Abstractions.FileSystem(), new ArchivePathResolver(new System.IO.Abstractions.FileSystem(), new ArchiveDatabaseOptions(_folder)),
			NullLogger<PhotoImageService>.Instance);

		var result = await sut.LoadAndResize("2020/a\0b.jpg", 320, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.OutsideArchive);
		result.Bytes.Should().BeNull();
	}

	[Fact]
	public void Resolve_GivenNullCharacterOnTheRealFileSystem_ShouldReturnNullWithoutThrowing()
	{
		var sut = new ArchivePathResolver(new System.IO.Abstractions.FileSystem(), new ArchiveDatabaseOptions(_folder));

		sut.Resolve("a\0b.jpg").Should().BeNull();
	}

	private static void CopyFolder(string source, string target)
	{
		foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
		{
			Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, directory)));
		}
		foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
		{
			File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)));
		}
	}
}

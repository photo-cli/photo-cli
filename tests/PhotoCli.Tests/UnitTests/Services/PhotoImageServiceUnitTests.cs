using System.IO.Abstractions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

namespace PhotoCli.Tests.UnitTests.Services;

public class PhotoImageServiceUnitTests
{
	private const int JpegQuality = 80;

	private static string ArchivePath => MockFileSystemHelper.Path("/archive");

	private static PhotoImageService CreateSut(IFileSystem fileSystem, string? archivePath)
	{
		var archivePathResolver = new ArchivePathResolver(fileSystem, new ArchiveDatabaseOptions(archivePath ?? string.Empty));
		return new PhotoImageService(fileSystem, archivePathResolver, NullLogger<PhotoImageService>.Instance);
	}

	private static byte[] CreateJpeg(int width, int height)
	{
		using var image = new Image<Rgba32>(width, height);
		using var memoryStream = new MemoryStream();
		image.SaveAsJpeg(memoryStream, new JpegEncoder { Quality = 90 });
		return memoryStream.ToArray();
	}

	private static (MockFileSystem FileSystem, string RelativePath) FileSystemWithPhoto(byte[] bytes)
	{
		const string relativePath = "2020/06/15/photo.jpg";
		var fullPath = MockFileSystemHelper.Combine("/archive", "2020", "06", "15", "photo.jpg");
		var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [fullPath] = new(bytes) });
		return (fileSystem, relativePath);
	}

	[Fact]
	public async Task LoadAndResize_GivenHeaderDeclaringMoreThanMaxPixels_ShouldReturnLoadFailedWithoutDecoding()
	{
		// A few hundred bytes declaring 20000×20000 pixels: decoding it would allocate more than a gigabyte.
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreatePngHeader(20_000, 20_000));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.LoadFailed);
		result.ErrorMessage.Should().StartWith("Image is too large to render (20000×20000 pixels, at most 200 megapixels)");
	}

	[Fact]
	public async Task LoadAndResize_GivenUnexpectedExceptionWhileReading_ShouldReturnLoadFailed()
	{
		var mockFileSystem = new MockFileSystem();
		var file = new Mock<IFile>();
		file.Setup(s => s.Exists(It.IsAny<string>())).Returns(true);
		file.Setup(s => s.OpenRead(It.IsAny<string>())).Throws(new UnauthorizedAccessException("denied"));
		var fileSystem = new Mock<IFileSystem>();
		fileSystem.Setup(s => s.Path).Returns(mockFileSystem.Path);
		fileSystem.Setup(s => s.File).Returns(file.Object);
		var sut = CreateSut(fileSystem.Object, ArchivePath);

		var result = await sut.LoadAndResize("photo.jpg", 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.LoadFailed);
	}

	[Fact]
	public async Task LoadAndResize_GivenCanceledToken_ShouldThrowOperationCanceledException()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateJpeg(400, 300));
		var sut = CreateSut(fileSystem, ArchivePath);

		var load = () => sut.LoadAndResize(relativePath, 1280, JpegQuality, new CancellationToken(true));

		await load.Should().ThrowAsync<OperationCanceledException>();
	}

	/// <summary>
	/// PNG signature, an IHDR chunk with the given size and an IEND chunk, without any pixel data.
	/// </summary>
	private static byte[] CreatePngHeader(int width, int height)
	{
		using var stream = new MemoryStream();
		stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
		var header = new byte[13];
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0), width);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
		header[8] = 8; // bit depth
		header[9] = 2; // color type: RGB
		WritePngChunk(stream, "IHDR", header);
		WritePngChunk(stream, "IEND", []);
		return stream.ToArray();
	}

	private static void WritePngChunk(Stream stream, string type, byte[] data)
	{
		var lengthBytes = new byte[4];
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(lengthBytes, data.Length);
		stream.Write(lengthBytes);
		var typeAndData = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
		stream.Write(typeAndData);
		var crcBytes = new byte[4];
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBytes, Crc32(typeAndData));
		stream.Write(crcBytes);
	}

	private static uint Crc32(byte[] bytes)
	{
		var crc = 0xFFFFFFFFu;
		foreach (var b in bytes)
		{
			crc ^= b;
			for (var bit = 0; bit < 8; bit++)
			{
				crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
			}
		}
		return ~crc;
	}

	[Fact]
	public async Task LoadAndResize_GivenMissingArchivePath_ShouldReturnArchivePathMissing()
	{
		var sut = CreateSut(new MockFileSystem(), null);

		var result = await sut.LoadAndResize("photo.jpg", 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.ArchivePathMissing);
	}

	[Fact]
	public async Task LoadAndResize_GivenFileNotOnDisk_ShouldReturnFileNotFound()
	{
		var sut = CreateSut(new MockFileSystem(), ArchivePath);

		var result = await sut.LoadAndResize("missing.jpg", 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.FileNotFound);
	}

	[Fact]
	public async Task LoadAndResize_GivenImageLargerThanMaxDimension_ShouldDownscaleAndReturnJpeg()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateJpeg(4000, 3000));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful);
		result.MimeType.Should().Be("image/jpeg");
		using var resized = Image.Load(result.Bytes!);
		resized.Width.Should().Be(1280);
		resized.Height.Should().Be(960);
	}

	[Fact]
	public async Task LoadAndResize_GivenImageSmallerThanMaxDimension_ShouldNotUpscale()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateJpeg(800, 600));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful);
		using var output = Image.Load(result.Bytes!);
		output.Width.Should().Be(800);
		output.Height.Should().Be(600);
	}

	[Fact]
	public async Task LoadAndResize_GivenNonImageBytes_ShouldReturnUnsupportedFormat()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto("this is not an image"u8.ToArray());
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.UnsupportedFormat);
	}

	[Fact]
	public async Task LoadAndCropSquare_GivenLandscapeImage_ShouldReturnSquareJpeg()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateJpeg(1200, 800));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndCropSquare(relativePath, 360, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful);
		using var output = Image.Load(result.Bytes!);
		output.Width.Should().Be(360);
		output.Height.Should().Be(360);
	}

	[Fact]
	public async Task LoadAndResize_GivenExifOrientation_ShouldRotatePixelsAndDropMetadata()
	{
		using var image = new Image<Rgba32>(400, 200);
		image.Metadata.ExifProfile = new ExifProfile();
		image.Metadata.ExifProfile.SetValue(ExifTag.Orientation, (ushort)6);
		using var memoryStream = new MemoryStream();
		await image.SaveAsJpegAsync(memoryStream);
		var (fileSystem, relativePath) = FileSystemWithPhoto(memoryStream.ToArray());
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		using var output = Image.Load(result.Bytes!);
		output.Width.Should().Be(200);
		output.Height.Should().Be(400);
		output.Metadata.ExifProfile.Should().BeNull();
	}

	[Fact]
	public async Task LoadAndResize_GivenHeic_ShouldDecodeWithImageMagickAndReturnJpeg()
	{
		var heicBytes = await File.ReadAllBytesAsync(Path.Combine("TestImages", "Exif", "Exif-HasCoordinateAndDate.HEIC"));
		var (fileSystem, relativePath) = FileSystemWithPhoto(heicBytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 640, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		result.MimeType.Should().Be("image/jpeg");
		using var output = Image.Load(result.Bytes!);
		Math.Max(output.Width, output.Height).Should().Be(640);
	}

	[Theory]
	[InlineData("../secret.jpg")]
	[InlineData("2020/../../secret.jpg")]
	public async Task LoadAndResize_GivenPathOutsideArchive_ShouldReturnOutsideArchiveWithoutReading(string relativePath)
	{
		var secretPath = MockFileSystemHelper.Path("/secret.jpg");
		var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [secretPath] = new(CreateJpeg(10, 10)) });
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.OutsideArchive);
		result.Bytes.Should().BeNull();
	}

	[Fact]
	public async Task LoadAndResize_GivenRootedPath_ShouldReturnOutsideArchive()
	{
		var (fileSystem, _) = FileSystemWithPhoto(CreateJpeg(10, 10));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(MockFileSystemHelper.Combine("/archive", "2020", "06", "15", "photo.jpg"), 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.OutsideArchive);
	}

	[Fact]
	public async Task LoadAndResize_GivenUndecodableFileWithUnknownExtension_ShouldReturnUnsupportedFormat()
	{
		var fullPath = MockFileSystemHelper.Combine("/archive", "notes.txt");
		var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [fullPath] = new("not an image") });
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize("notes.txt", 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.UnsupportedFormat);
	}
}

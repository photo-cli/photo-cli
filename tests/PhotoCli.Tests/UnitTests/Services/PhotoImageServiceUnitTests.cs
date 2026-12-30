using System.IO.Abstractions;
using System.Text;
using ImageMagick;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.FileType;
using MetadataExtractor.Formats.Icc;
using MetadataExtractor.Formats.Jfif;
using MetadataExtractor.Formats.Jpeg;
using ImageMetadataReader = MetadataExtractor.ImageMetadataReader;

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

	private static MagickImage CreateImage(int width, int height, IMagickColor<byte> color) => new(color, (uint)width, (uint)height);

	/// <summary>
	/// ImageMagick writes the orientation of the image into its EXIF profile, when it has one.
	/// </summary>
	private static void SetOrientation(MagickImage image, Orientation orientation)
	{
		var exifProfile = new ExifProfile();
		exifProfile.SetValue(ExifTag.Orientation, (ushort)orientation);
		image.SetProfile(exifProfile);
		image.Orientation = orientation;
	}

	private static byte[] CreateJpeg(int width, int height)
	{
		using var image = CreateImage(width, height, MagickColors.Black);
		return Encode(image, "jpeg");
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
	/// PNG signature, an IHDR chunk with the given size, an empty IDAT chunk and an IEND chunk, without any pixel data.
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
		WritePngChunk(stream, "IDAT", []);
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
		using var resized = new MagickImage(result.Bytes!);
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
		using var output = new MagickImage(result.Bytes!);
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
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(360);
		output.Height.Should().Be(360);
	}

	[Fact]
	public async Task LoadAndResize_GivenExifOrientation_ShouldRotatePixelsAndDropMetadata()
	{
		using var image = CreateImage(400, 200, MagickColors.Black);
		SetOrientation(image, Orientation.RightTop);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, "jpeg"));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(200);
		output.Height.Should().Be(400);
		output.GetExifProfile().Should().BeNull();
	}

	[Theory]
	[InlineData(Orientation.TopLeft)]
	[InlineData(Orientation.TopRight)]
	[InlineData(Orientation.BottomRight)]
	[InlineData(Orientation.BottomLeft)]
	[InlineData(Orientation.LeftTop)]
	[InlineData(Orientation.RightTop)]
	[InlineData(Orientation.RightBottom)]
	[InlineData(Orientation.LeftBottom)]
	public async Task Render_GivenEveryExifOrientation_ShouldTurnThePhotoUpright(Orientation orientation)
	{
		// A different color in each corner tells every rotation and mirroring apart; ImageMagick's AutoOrient gives the expected one.
		using var image = CreateImage(400, 200, MagickColors.Red);
		using var green = CreateImage(200, 100, MagickColors.Lime);
		using var blue = CreateImage(200, 100, MagickColors.Blue);
		using var white = CreateImage(200, 100, MagickColors.White);
		image.Composite(green, 200, 0, CompositeOperator.Over);
		image.Composite(blue, 0, 100, CompositeOperator.Over);
		image.Composite(white, 200, 100, CompositeOperator.Over);
		SetOrientation(image, orientation);
		var bytes = Encode(image, "jpeg");
		using var upright = new MagickImage(bytes);
		upright.Orientation.Should().Be(orientation);
		upright.AutoOrient();
		var (fileSystem, relativePath) = FileSystemWithPhoto(bytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var resized = await sut.LoadAndResize(relativePath, 100, JpegQuality);
		var cropped = await sut.LoadAndCropSquare(relativePath, 60, JpegQuality);

		using var resizedOutput = new MagickImage(resized.Bytes!);
		(resizedOutput.Width, resizedOutput.Height).Should().Be((upright.Width / 4, upright.Height / 4));
		using var croppedOutput = new MagickImage(cropped.Bytes!);
		using (new AssertionScope())
		{
			foreach (var (x, y) in new[] { (0.2, 0.2), (0.8, 0.2), (0.2, 0.8), (0.8, 0.8) })
			{
				var expected = ColorAt(upright, x, y);
				ShouldBeCloseTo(ColorAt(resizedOutput, x, y), expected);
				ShouldBeCloseTo(ColorAt(croppedOutput, x, y), expected);
			}
		}
	}

	[Fact]
	public async Task LoadAndResize_GivenColorProfile_ShouldConvertTheColorsToSrgb()
	{
		// The same numbers are a more saturated color in Adobe RGB: without the conversion the rendered copy looks dull.
		using var image = CreateImage(400, 200, MagickColor.FromRgb(120, 180, 90));
		image.SetProfile(ColorProfiles.AdobeRGB1998);
		var bytes = Encode(image, "jpeg");
		using var expected = new MagickImage(bytes);
		expected.TransformColorSpace(ColorProfiles.SRGB).Should().BeTrue();
		var (fileSystem, relativePath) = FileSystemWithPhoto(bytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 100, JpegQuality);

		using var output = new MagickImage(result.Bytes!);
		((int)ColorAt(expected, 0.5, 0.5).R).Should().BeLessThan(110, "the test color changes in sRGB");
		ShouldBeCloseTo(ColorAt(output, 0.5, 0.5), ColorAt(expected, 0.5, 0.5));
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
		using var output = new MagickImage(result.Bytes!);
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

	#region Metadata

	// Rendered copies are served where the location of a photo may be hidden (view_* tools, web renditions): they must not carry GPS, camera or author metadata.

	private const string SecretCity = "Secret City";

	/// <summary>
	/// The only metadata a rendered JPEG may carry: its structure, and the color profile.
	/// </summary>
	private static readonly Type[] ImageStructureDirectories =
		[typeof(JpegDirectory), typeof(JfifDirectory), typeof(HuffmanTablesDirectory), typeof(FileTypeDirectory), typeof(IccDirectory)];

	public static TheoryData<string, bool> PhotosWithGpsCoordinate => new()
	{
		{ TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, false },
		{ TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath, true },
		{ TestImagesPathHelper.HasGpsCoordinate.FilePath, false },
		{ TestImagesPathHelper.HasGpsCoordinate.FilePath, true },
		{ TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath, false },
		{ TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath, true },
	};

	[Theory]
	[MemberData(nameof(PhotosWithGpsCoordinate))]
	public async Task Render_GivenPhotoWithGpsCoordinate_ShouldReturnJpegWithoutMetadata(string filePath, bool cropSquare)
	{
		var bytes = await File.ReadAllBytesAsync(filePath);
		ReadDirectories(bytes).OfType<GpsDirectory>().Should().ContainSingle().Which.TryGetGeoLocation(out _).Should().BeTrue("the test photo has a location");
		var (fileSystem, relativePath) = FileSystemWithPhoto(bytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = cropSquare ? await sut.LoadAndCropSquare(relativePath, 120, JpegQuality) : await sut.LoadAndResize(relativePath, 320, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		ShouldCarryNoMetadata(result.Bytes!);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Render_GivenJpegWithGpsInExifXmpAndIptc_ShouldDropEveryProfile(bool cropSquare)
	{
		using var image = CreateImage(400, 300, MagickColors.Black);
		var exifProfile = new ExifProfile();
		exifProfile.SetValue(ExifTag.GPSLatitudeRef, "N");
		exifProfile.SetValue(ExifTag.GPSLatitude, [new ImageMagick.Rational(47, 1), new ImageMagick.Rational(30, 1), new ImageMagick.Rational(8, 1)]);
		exifProfile.SetValue(ExifTag.GPSLongitudeRef, "E");
		exifProfile.SetValue(ExifTag.GPSLongitude, [new ImageMagick.Rational(19, 1), new ImageMagick.Rational(2, 1), new ImageMagick.Rational(5, 1)]);
		exifProfile.SetValue(ExifTag.Make, "Camera Maker");
		image.SetProfile(exifProfile);
		image.SetProfile(new XmpProfile(XmpWithGpsLatitude()));
		var iptcProfile = new IptcProfile();
		iptcProfile.SetValue(IptcTag.City, SecretCity);
		image.SetProfile(iptcProfile);
		var bytes = Encode(image, "jpeg");
		ReadDirectories(bytes).Select(d => d.GetType()).Should().Contain([typeof(GpsDirectory), typeof(MetadataExtractor.Formats.Xmp.XmpDirectory), typeof(MetadataExtractor.Formats.Iptc.IptcDirectory)]);
		var (fileSystem, relativePath) = FileSystemWithPhoto(bytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = cropSquare ? await sut.LoadAndCropSquare(relativePath, 120, JpegQuality) : await sut.LoadAndResize(relativePath, 320, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		ShouldCarryNoMetadata(result.Bytes!);
		var text = Encoding.ASCII.GetString(result.Bytes!);
		text.Should().NotContain("GPSLatitude").And.NotContain(SecretCity).And.NotContain("Camera Maker");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Render_GivenTiffWithExifXmpAndIptc_ShouldStripEveryProfileWithImageMagick(bool cropSquare)
	{
		// TIFF goes to ImageMagick, which drops metadata with Strip().
		using var magickImage = new MagickImage(await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateJPEGDirectory.FilePath));
		magickImage.SetProfile(new XmpProfile(XmpWithGpsLatitude()));
		var iptcProfile = new IptcProfile();
		iptcProfile.SetValue(IptcTag.City, SecretCity);
		magickImage.SetProfile(iptcProfile);
		var bytes = magickImage.ToByteArray(MagickFormat.Tiff);
		ReadDirectories(bytes).Select(d => d.GetType()).Should()
			.Contain([typeof(ExifIfd0Directory), typeof(MetadataExtractor.Formats.Xmp.XmpDirectory), typeof(MetadataExtractor.Formats.Iptc.IptcDirectory)]);
		var (fileSystem, relativePath) = FileSystemWithPhoto(bytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = cropSquare ? await sut.LoadAndCropSquare(relativePath, 120, JpegQuality) : await sut.LoadAndResize(relativePath, 320, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		ShouldCarryNoMetadata(result.Bytes!);
		var text = Encoding.ASCII.GetString(result.Bytes!);
		text.Should().NotContain("GPSLatitude").And.NotContain(SecretCity).And.NotContain("Apple");
	}

	private static byte[] XmpWithGpsLatitude() => Encoding.UTF8.GetBytes(
		"<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">" +
		"<rdf:Description rdf:about=\"\" xmlns:exif=\"http://ns.adobe.com/exif/1.0/\" exif:GPSLatitude=\"47,30.1N\" exif:GPSLongitude=\"19,2.1E\"/>" +
		"</rdf:RDF></x:xmpmeta>");

	private static IReadOnlyList<MetadataExtractor.Directory> ReadDirectories(byte[] bytes)
	{
		using var stream = new MemoryStream(bytes);
		return ImageMetadataReader.ReadMetadata(stream);
	}

	private static void ShouldCarryNoMetadata(byte[] jpeg)
	{
		ReadDirectories(jpeg).Select(d => d.GetType()).Should().OnlyContain(type => ImageStructureDirectories.Contains(type));
		using var image = new MagickImage(jpeg);
		image.GetExifProfile().Should().BeNull();
		image.GetXmpProfile().Should().BeNull();
		image.GetIptcProfile().Should().BeNull();
	}

	#endregion

	#region Formats

	private static readonly MagickColor Red = MagickColor.FromRgb(220, 20, 20);
	private static readonly MagickColor Blue = MagickColor.FromRgb(20, 20, 220);

	private static byte[] Encode(MagickImage image, string format)
	{
		image.Quality = format == "webp" ? 100u : 90u;
		return image.ToByteArray(FormatOf(format));
	}

	private static MagickFormat FormatOf(string format) => format switch
	{
		"png" => MagickFormat.Png,
		"webp" => MagickFormat.WebP,
		"gif" => MagickFormat.Gif,
		"bmp" => MagickFormat.Bmp,
		"tiff" => MagickFormat.Tiff,
		_ => MagickFormat.Jpeg,
	};

	/// <summary>
	/// A GIF whose first frame is red, followed by blue ones.
	/// </summary>
	private static byte[] CreateAnimatedGif(int blueFrames)
	{
		using var frames = new MagickImageCollection { CreateImage(64, 64, Red) };
		for (var i = 0; i < blueFrames; i++)
		{
			frames.Add(CreateImage(64, 64, Blue));
		}
		return frames.ToByteArray(MagickFormat.Gif);
	}

	private static IMagickColor<byte> ColorAt(MagickImage image, double x, double y)
	{
		using var pixels = image.GetPixels();
		return pixels.GetPixel((int)(image.Width * x), (int)(image.Height * y)).ToColor()!;
	}

	private static void ShouldBeCloseTo(IMagickColor<byte> color, IMagickColor<byte> expected)
	{
		((int)color.R).Should().BeCloseTo(expected.R, 12);
		((int)color.G).Should().BeCloseTo(expected.G, 12);
		((int)color.B).Should().BeCloseTo(expected.B, 12);
	}

	private static void ShouldBeRed(MagickImage image) => ShouldBeCloseTo(ColorAt(image, 0.5, 0.5), Red);

	[Theory]
	[InlineData("png")]
	[InlineData("webp")]
	[InlineData("gif")]
	[InlineData("bmp")]
	[InlineData("tiff")]
	public async Task LoadAndResize_GivenSupportedFormat_ShouldReturnDownscaledJpeg(string format)
	{
		using var image = CreateImage(800, 400, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 200, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		result.MimeType.Should().Be("image/jpeg");
		result.Bytes.Should().StartWith(new byte[] { 0xFF, 0xD8, 0xFF });
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(200);
		output.Height.Should().Be(100);
		ShouldBeRed(output);
	}

	[Theory]
	[InlineData("jpeg")]
	[InlineData("tiff")]
	public async Task LoadAndResize_GivenImageSmallerThanMaxDimension_ShouldKeepItsSize(string format)
	{
		using var image = CreateImage(100, 50, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(100);
		output.Height.Should().Be(50);
	}

	[Theory]
	[InlineData("jpeg")]
	[InlineData("tiff")]
	public async Task LoadAndCropSquare_GivenPortraitImage_ShouldReturnSquareJpeg(string format)
	{
		using var image = CreateImage(300, 600, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndCropSquare(relativePath, 120, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(120);
		output.Height.Should().Be(120);
		ShouldBeRed(output);
	}

	[Theory]
	[InlineData("jpeg")]
	[InlineData("tiff")]
	public async Task LoadAndCropSquare_GivenImageSmallerThanSize_ShouldUpscaleToTheSquare(string format)
	{
		// Thumbnails always have the requested size, a small photo is upscaled to fill it.
		using var image = CreateImage(100, 50, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndCropSquare(relativePath, 360, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(360);
		output.Height.Should().Be(360);
	}

	[Fact]
	public async Task LoadAndCropSquare_GivenHeic_ShouldDecodeWithImageMagickAndReturnSquareJpeg()
	{
		var heicBytes = await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath);
		var (fileSystem, relativePath) = FileSystemWithPhoto(heicBytes);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndCropSquare(relativePath, 200, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		output.Width.Should().Be(200);
		output.Height.Should().Be(200);
	}

	[Fact]
	public async Task LoadAndResize_GivenTiffHeaderDeclaringMoreThanMaxPixels_ShouldReturnLoadFailedWithoutDecoding()
	{
		// TIFF goes to ImageMagick, which reads the size from the header (Ping) before decoding.
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateTiffHeader(20_000, 20_000));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.LoadFailed);
		result.ErrorMessage.Should().StartWith("Image is too large to render (20000×20000 pixels, at most 200 megapixels)");
	}

	[Fact]
	public async Task LoadAndResize_GivenAnimatedGif_ShouldRenderTheFirstFrame()
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateAnimatedGif(blueFrames: 2));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		ShouldBeRed(output);
	}

	[Fact]
	public async Task LoadAndResize_GivenAnimatedGifWithBrokenLaterFrame_ShouldRenderTheFirstFrame()
	{
		// Only the first frame is rendered, the decoder must not read (and fail on) the others.
		var gif = CreateAnimatedGif(blueFrames: 1);
		var secondFrame = GifImageDescriptorOffsets(gif)[1];
		gif[secondFrame + 5] = 0; // width: 0
		gif[secondFrame + 6] = 0;
		var (fileSystem, relativePath) = FileSystemWithPhoto(gif);
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
		using var output = new MagickImage(result.Bytes!);
		ShouldBeRed(output);
	}

	/// <summary>
	/// Offsets of the image descriptors (one per frame) of a GIF file.
	/// </summary>
	private static List<int> GifImageDescriptorOffsets(byte[] gif)
	{
		var offsets = new List<int>();
		var offset = 13; // header and logical screen descriptor
		if ((gif[10] & 0x80) != 0)
		{
			offset += 3 << ((gif[10] & 0x07) + 1); // global color table
		}
		while (gif[offset] != 0x3B)
		{
			if (gif[offset] == 0x21)
			{
				offset += 2; // extension introducer and label
			}
			else
			{
				offsets.Add(offset);
				var packed = gif[offset + 9];
				offset += 10;
				if ((packed & 0x80) != 0)
				{
					offset += 3 << ((packed & 0x07) + 1); // local color table
				}
				offset++; // LZW minimum code size
			}
			while (gif[offset] != 0)
			{
				offset += gif[offset] + 1; // data sub-blocks
			}
			offset++;
		}
		return offsets;
	}

	/// <summary>
	/// Little-endian TIFF with one 8-bit grayscale strip of the given size, and only a few bytes of pixel data.
	/// </summary>
	private static byte[] CreateTiffHeader(int width, int height)
	{
		(ushort Tag, ushort Type, uint Value)[] entries =
		[
			(256, 4, (uint)width), // ImageWidth, LONG
			(257, 4, (uint)height), // ImageLength, LONG
			(258, 3, 8), // BitsPerSample, SHORT
			(259, 3, 1), // Compression: none
			(262, 3, 1), // PhotometricInterpretation: black is zero
			(273, 4, 0), // StripOffsets, set below
			(277, 3, 1), // SamplesPerPixel
			(278, 4, (uint)height), // RowsPerStrip
			(279, 4, (uint)width * (uint)height), // StripByteCounts
		];
		const int ifdOffset = 8;
		var dataOffset = ifdOffset + 2 + entries.Length * 12 + 4;
		var bytes = new byte[dataOffset + 16];
		"II"u8.CopyTo(bytes);
		System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 42);
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), ifdOffset);
		System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ifdOffset), (ushort)entries.Length);
		for (var i = 0; i < entries.Length; i++)
		{
			var entry = bytes.AsSpan(ifdOffset + 2 + i * 12);
			var (tag, type, value) = entries[i];
			System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(entry, tag);
			System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], type);
			System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], 1);
			var entryValue = tag == 273 ? (uint)dataOffset : value;
			if (type == 3)
			{
				System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(entry[8..], (ushort)entryValue);
			}
			else
			{
				System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], entryValue);
			}
		}
		return bytes;
	}

	#endregion

	#region Arguments

	[Theory]
	[InlineData("jpeg", 0)]
	[InlineData("jpeg", -1)]
	[InlineData("tiff", -1)]
	[InlineData("tiff", int.MinValue)]
	public async Task Render_GivenNonPositiveSize_ShouldThrowArgumentOutOfRangeException(string format, int size)
	{
		using var image = CreateImage(100, 50, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var resize = () => sut.LoadAndResize(relativePath, size, JpegQuality);
		var cropSquare = () => sut.LoadAndCropSquare(relativePath, size, JpegQuality);

		await resize.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("maxDimension");
		await cropSquare.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("size");
	}

	[Theory]
	[InlineData("jpeg", 0)]
	[InlineData("jpeg", 101)]
	[InlineData("tiff", -1)]
	[InlineData("tiff", 101)]
	public async Task Render_GivenJpegQualityOutOfRange_ShouldThrowArgumentOutOfRangeException(string format, int jpegQuality)
	{
		using var image = CreateImage(100, 50, Red);
		var (fileSystem, relativePath) = FileSystemWithPhoto(Encode(image, format));
		var sut = CreateSut(fileSystem, ArchivePath);

		var resize = () => sut.LoadAndResize(relativePath, 1280, jpegQuality);
		var cropSquare = () => sut.LoadAndCropSquare(relativePath, 120, jpegQuality);

		await resize.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("jpegQuality");
		await cropSquare.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("jpegQuality");
	}

	[Theory]
	[InlineData(1)]
	[InlineData(100)]
	public async Task Render_GivenJpegQualityBounds_ShouldRender(int jpegQuality)
	{
		var (fileSystem, relativePath) = FileSystemWithPhoto(CreateJpeg(100, 50));
		var sut = CreateSut(fileSystem, ArchivePath);

		var result = await sut.LoadAndCropSquare(relativePath, 1, jpegQuality);

		result.Status.Should().Be(PhotoImageStatus.Successful, result.ErrorMessage);
	}

	#endregion

	#region File removed while rendering

	[Theory]
	[InlineData(typeof(FileNotFoundException))]
	[InlineData(typeof(DirectoryNotFoundException))]
	public async Task LoadAndResize_GivenFileRemovedAfterTheExistsCheck_ShouldReturnFileNotFound(Type exceptionType)
	{
		var mockFileSystem = new MockFileSystem();
		var file = new Mock<IFile>();
		file.Setup(s => s.Exists(It.IsAny<string>())).Returns(true);
		file.Setup(s => s.OpenRead(It.IsAny<string>())).Throws((Exception)Activator.CreateInstance(exceptionType)!);
		var fileSystem = new Mock<IFileSystem>();
		fileSystem.Setup(s => s.Path).Returns(mockFileSystem.Path);
		fileSystem.Setup(s => s.File).Returns(file.Object);
		var sut = CreateSut(fileSystem.Object, ArchivePath);

		var result = await sut.LoadAndResize("photo.jpg", 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.FileNotFound);
	}

	[Fact]
	public async Task LoadAndResize_GivenFileRemovedBeforeImageMagickReadsIt_ShouldReturnFileNotFound()
	{
		// SkiaSharp can't decode HEIC, ImageMagick opens the file a second time.
		var heicBytes = await File.ReadAllBytesAsync(TestImagesPathHelper.HasCoordinateAndDateHeicDirectory.FilePath);
		var (mockFileSystem, relativePath) = FileSystemWithPhoto(heicBytes);
		var file = new Mock<IFile>();
		file.Setup(s => s.Exists(It.IsAny<string>())).Returns(true);
		var openCount = 0;
		file.Setup(s => s.OpenRead(It.IsAny<string>())).Returns((string path) => ++openCount == 1 ? mockFileSystem.File.OpenRead(path) : throw new FileNotFoundException());
		var fileSystem = new Mock<IFileSystem>();
		fileSystem.Setup(s => s.Path).Returns(mockFileSystem.Path);
		fileSystem.Setup(s => s.File).Returns(file.Object);
		var sut = CreateSut(fileSystem.Object, ArchivePath);

		var result = await sut.LoadAndResize(relativePath, 1280, JpegQuality);

		result.Status.Should().Be(PhotoImageStatus.FileNotFound);
		file.Verify(s => s.OpenRead(It.IsAny<string>()), Times.Exactly(2));
	}

	#endregion
}

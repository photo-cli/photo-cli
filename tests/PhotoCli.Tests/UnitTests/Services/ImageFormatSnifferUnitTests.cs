using ImageMagick;

namespace PhotoCli.Tests.UnitTests.Services;

public class ImageFormatSnifferUnitTests
{
	[Fact]
	public void Detect_GivenHeicTestImage_ShouldReturnHeic()
	{
		var header = File.ReadAllBytes(Path.Combine("TestImages", "Exif", "Exif-HasCoordinateAndDate.HEIC")).Take(ImageFormatSniffer.HeaderLength).ToArray();

		ImageFormatSniffer.Detect(header).Should().Be(MagickFormat.Heic);
	}

	public static TheoryData<byte[], MagickFormat?> Headers => new()
	{
		{ [0xFF, 0xD8, 0xFF, 0xE0, 0, 0], MagickFormat.Jpeg },
		{ [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0], MagickFormat.Png },
		{ "RIFF\0\0\0\0WEBPVP8 "u8.ToArray(), MagickFormat.WebP },
		{ [0x49, 0x49, 0x2A, 0x00, 8, 0, 0, 0], MagickFormat.Tiff },
		{ [0x4D, 0x4D, 0x00, 0x2A, 0, 0, 0, 8], MagickFormat.Tiff },
		{ [0, 0, 0, 0x1C, .. "ftypavif"u8.ToArray(), 0, 0, 0, 0, .. "mif1miaf"u8.ToArray()], MagickFormat.Avif },
		{ [0, 0, 0, 0x18, .. "ftypmif1"u8.ToArray(), 0, 0, 0, 0, .. "heic"u8.ToArray()], MagickFormat.Heic },
		{ "<svg xmlns=\"http://www.w3.org/2000/svg\">"u8.ToArray(), null },
		{ "push graphic-context"u8.ToArray(), null },
		{ "%!PS-Adobe-3.0"u8.ToArray(), null },
		{ [0, 0, 0, 0x14, .. "ftypisom"u8.ToArray(), 0, 0, 0, 0, .. "mp41"u8.ToArray()], null },
		{ [], null },
	};

	[Theory]
	[MemberData(nameof(Headers))]
	public void Detect_GivenHeader_ShouldReturnAllowedFormatOrNull(byte[] header, MagickFormat? expected)
	{
		ImageFormatSniffer.Detect(header).Should().Be(expected);
	}
}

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

	public static TheoryData<string, byte[], MagickFormat?> TruncatedOrUnexpectedHeaders => new()
	{
		{ "truncated JPEG signature", [0xFF, 0xD8], null },
		{ "seven bytes of the PNG signature", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A], null },
		{ "RIFF container that isn't WEBP", "RIFF\0\0\0\0AVI LIST"u8.ToArray(), null },
		{ "RIFF header cut in the WEBP tag", "RIFF\0\0\0\0WEB"u8.ToArray(), null },
		{ "three bytes of the TIFF signature", [0x49, 0x49, 0x2A], null },
		{ "TIFF signature with the wrong byte order mark", [0x49, 0x49, 0x00, 0x2A, 8, 0, 0, 0], null },
		{ "fifteen byte ftyp header", Ftyp(0x18, "heic", "mif1").Take(15).ToArray(), null },
		{ "sixteen byte ftyp header", Ftyp(0x18, "heic", "mif1").Take(16).ToArray(), MagickFormat.Heic },
		{ "ftyp box size 0, HEIF major brand", Ftyp(0, "heic", "mif1"), MagickFormat.Heic },
		{ "ftyp box size 0, compatible brands aren't read", Ftyp(0, "isom", "heic"), null },
		{ "ftyp box size below 16, compatible brands aren't read", Ftyp(0x0C, "isom", "heic"), null },
		{ "ftyp box size cutting a compatible brand", Ftyp(0x13, "isom", "heic"), null },
		{ "ftyp box larger than the header, brands read up to its end", Ftyp(0x1000, "isom", "mp41", "heic"), MagickFormat.Heic },
		{ "ftyp box larger than the header, brand cut by its end", Ftyp(0x1000, "isom", "heic").Take(19).ToArray(), null },
		{ "ftyp box size above int.MaxValue", Ftyp(0xFFFFFFFF, "isom", "heic"), MagickFormat.Heic },
		{ "HEIF major brand with a compatible AVIF brand", Ftyp(0x1C, "mif1", "avif", "miaf"), MagickFormat.Avif },
		{ "HEIC major brand with a compatible AVIF brand", Ftyp(0x18, "heic", "avis"), MagickFormat.Avif },
		{ "AVIF brand outside of the ftyp box", [..Ftyp(0x14, "isom", "mp41"), .."avif"u8.ToArray()], null },
		{ "brands are case-sensitive", Ftyp(0x14, "HEIC", "AVIF"), null },
	};

	[Theory]
	[MemberData(nameof(TruncatedOrUnexpectedHeaders))]
	public void Detect_GivenTruncatedOrUnexpectedHeader_ShouldNotReadPastTheHeader(string description, byte[] header, MagickFormat? expected)
	{
		ImageFormatSniffer.Detect(header).Should().Be(expected, description);
	}

	/// <summary>
	/// ISO base media 'ftyp' box: size, type, major brand, minor version and compatible brands.
	/// </summary>
	private static byte[] Ftyp(uint boxSize, string majorBrand, params string[] compatibleBrands)
	{
		var size = new byte[4];
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(size, boxSize);
		return [..size, .."ftyp"u8.ToArray(), ..System.Text.Encoding.ASCII.GetBytes(majorBrand), 0, 0, 0, 0, ..compatibleBrands.SelectMany(System.Text.Encoding.ASCII.GetBytes)];
	}
}

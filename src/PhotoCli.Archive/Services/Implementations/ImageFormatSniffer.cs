using System.Text;
using ImageMagick;

namespace PhotoCli.Archive.Services.Implementations;

/// <summary>
/// Detects the photo formats SkiaSharp and ImageMagick may decode from the leading bytes of a file. Anything else is refused, so a file can never make
/// ImageMagick pick another coder (scripts, vector formats, delegates) by its content.
/// </summary>
internal static class ImageFormatSniffer
{
	public const int HeaderLength = 64;

	private static readonly HashSet<string> HeifBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "hevm", "hevs", "mif1", "msf1"];
	private static readonly HashSet<string> AvifBrands = ["avif", "avis"];

	/// <summary>
	/// JPEG, PNG, WebP, GIF and BMP. No other file is given to SkiaSharp, to keep the parsing surface small.
	/// </summary>
	public static bool IsDecodedBySkia(ReadOnlySpan<byte> header) =>
		Detect(header) is MagickFormat.Jpeg or MagickFormat.Png or MagickFormat.WebP
		|| (header.Length >= 6 && Ascii(header[..6]) is ("GIF87a" or "GIF89a"))
		|| (header.Length >= 2 && Ascii(header[..2]) == "BM");

	/// <summary>
	/// The format ImageMagick decodes the file as, or null when it must not decode it.
	/// </summary>
	public static MagickFormat? Detect(ReadOnlySpan<byte> header)
	{
		if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
		{
			return MagickFormat.Jpeg;
		}
		if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
		{
			return MagickFormat.Png;
		}
		if (header.Length >= 12 && Ascii(header[..4]) == "RIFF" && Ascii(header[8..12]) == "WEBP")
		{
			return MagickFormat.WebP;
		}
		if (header.Length >= 4 && ((header[0] == 0x49 && header[1] == 0x49 && header[2] == 0x2A && header[3] == 0x00) || (header[0] == 0x4D && header[1] == 0x4D && header[2] == 0x00 && header[3] == 0x2A)))
		{
			return MagickFormat.Tiff;
		}
		return DetectIsoBaseMedia(header);
	}

	/// <summary>
	/// HEIF / AVIF files start with an ISO base media 'ftyp' box listing a major brand and compatible brands.
	/// </summary>
	private static MagickFormat? DetectIsoBaseMedia(ReadOnlySpan<byte> header)
	{
		if (header.Length < 16 || Ascii(header[4..8]) != "ftyp")
		{
			return null;
		}
		var boxSize = (int)Math.Min((uint)(header[0] << 24 | header[1] << 16 | header[2] << 8 | header[3]), (uint)header.Length);
		var brands = new List<string> { Ascii(header[8..12]) };
		for (var offset = 16; offset + 4 <= boxSize; offset += 4)
		{
			brands.Add(Ascii(header[offset..(offset + 4)]));
		}
		if (brands.Any(AvifBrands.Contains))
		{
			return MagickFormat.Avif;
		}
		return brands.Any(HeifBrands.Contains) ? MagickFormat.Heic : null;
	}

	private static string Ascii(ReadOnlySpan<byte> bytes) => Encoding.ASCII.GetString(bytes);
}

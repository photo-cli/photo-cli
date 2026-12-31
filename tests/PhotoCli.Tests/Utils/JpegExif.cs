namespace PhotoCli.Tests.Utils;

/// <summary>Makes photos with two EXIF segments, as some editors and phones write them: the photo then has two of the EXIF directories.</summary>
public static class JpegExif
{
	/// <summary>The JPEG with the EXIF segment of another one right after its own.</summary>
	public static byte[] WithSecondBlock(byte[] jpeg, byte[] jpegOfSecondBlock)
	{
		var firstBlockEnd = ExifSegment(jpeg).End;
		return [.. jpeg[..firstBlockEnd], .. jpegOfSecondBlock[ExifSegment(jpegOfSecondBlock)], .. jpeg[firstBlockEnd..]];
	}

	/// <summary>The segment APP1 that starts with "Exif".</summary>
	private static System.Range ExifSegment(byte[] jpeg)
	{
		// After the start of image marker (2 bytes) come segments: 0xFF, a marker, then a big-endian length that counts itself and the data.
		var offset = 2;
		while (offset + 4 <= jpeg.Length && jpeg[offset] == 0xFF)
		{
			var marker = jpeg[offset + 1];
			var length = (jpeg[offset + 2] << 8) | jpeg[offset + 3];
			var segmentEnd = offset + 2 + length;
			const byte app1 = 0xE1;
			if (marker == app1 && length >= 6 && jpeg.AsSpan(offset + 4, 4).SequenceEqual("Exif"u8))
			{
				return offset..segmentEnd;
			}
			offset = segmentEnd;
		}
		throw new InvalidOperationException("The test photo has no EXIF segment.");
	}
}

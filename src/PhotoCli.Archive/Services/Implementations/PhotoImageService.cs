using System.IO.Abstractions;
using ImageMagick;
using SkiaSharp;

namespace PhotoCli.Archive.Services.Implementations;

public class PhotoImageService : IPhotoImageService
{
	private const string JpegMimeType = "image/jpeg";

	/// <summary>
	/// Largest image (width × height) rendered, checked from the file header before decoding: 200 megapixels covers the largest camera sensors and moderate
	/// panoramas. A larger image, or a small file declaring huge dimensions (a decompression bomb), would take gigabytes of memory to decode.
	/// </summary>
	internal const long MaxPixelCount = 200_000_000;

	private readonly IFileSystem _fileSystem;
	private readonly IArchivePathResolver _archivePathResolver;
	private readonly ILogger<PhotoImageService> _logger;

	public PhotoImageService(IFileSystem fileSystem, IArchivePathResolver archivePathResolver, ILogger<PhotoImageService> logger)
	{
		_fileSystem = fileSystem;
		_archivePathResolver = archivePathResolver;
		_logger = logger;
	}

	public Task<PhotoImageResult> LoadAndResize(string relativePath, int maxDimension, int jpegQuality, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDimension);
		ThrowIfJpegQualityOutOfRange(jpegQuality);
		return Render(relativePath, maxDimension, false, jpegQuality, cancellationToken);
	}

	public Task<PhotoImageResult> LoadAndCropSquare(string relativePath, int size, int jpegQuality, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
		ThrowIfJpegQualityOutOfRange(jpegQuality);
		return Render(relativePath, size, true, jpegQuality, cancellationToken);
	}

	private static void ThrowIfJpegQualityOutOfRange(int jpegQuality)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(jpegQuality, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(jpegQuality, 100);
	}

	private async Task<PhotoImageResult> Render(string relativePath, int size, bool cropSquare, int jpegQuality, CancellationToken cancellationToken)
	{
		if (!_archivePathResolver.HasArchiveRoot)
		{
			return PhotoImageResult.Failure(PhotoImageStatus.ArchivePathMissing, "Archive path is missing.");
		}

		// Paths come from the archive database, the resolver is a second line of defense against paths that point outside the archive folder.
		var fullPath = _archivePathResolver.Resolve(relativePath);
		if (fullPath == null)
		{
			return PhotoImageResult.Failure(PhotoImageStatus.OutsideArchive, $"Photo path is outside of the archive folder: {relativePath}");
		}

		if (!_fileSystem.File.Exists(fullPath))
		{
			return FileNotFound(relativePath);
		}

		try
		{
			var encoded = await ReadWhenSkiaDecodes(fullPath, cancellationToken);
			var result = encoded == null ? null : RenderWithSkia(encoded, relativePath, size, cropSquare, jpegQuality, cancellationToken);
			return result ?? await RenderWithImageMagick(fullPath, relativePath, size, cropSquare, jpegQuality, cancellationToken);
		}
		catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
		{
			// Removed after the Exists check.
			return FileNotFound(relativePath);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// I/O and processing errors, and any other failure (for example OutOfMemoryException): one photo must not fail a whole batch.
			_logger.LogWarning(ex, "Failed to load image {RelativePath}", relativePath);
			return PhotoImageResult.Failure(PhotoImageStatus.LoadFailed, $"Failed to load image: {relativePath}");
		}
	}

	private static PhotoImageResult FileNotFound(string relativePath) =>
		PhotoImageResult.Failure(PhotoImageStatus.FileNotFound, $"Photo file not found on disk: {relativePath}");

	private static bool IsTooLarge(long width, long height) => width * height > MaxPixelCount;

	private static PhotoImageResult TooLarge(string relativePath, long width, long height) =>
		PhotoImageResult.Failure(PhotoImageStatus.LoadFailed, $"Image is too large to render ({width}×{height} pixels, at most {MaxPixelCount / 1_000_000} megapixels): {relativePath}");

	/// <summary>
	/// Reads a file SkiaSharp decodes (<see cref="ImageFormatSniffer.IsDecodedBySkia"/>), or returns null for any other one. The bytes are read here rather than by
	/// a stream passed to SkiaSharp: an exception of the stream (I/O, cancellation) must not cross its native code.
	/// </summary>
	private async Task<byte[]?> ReadWhenSkiaDecodes(string fullPath, CancellationToken cancellationToken)
	{
		await using var inputStream = _fileSystem.File.OpenRead(fullPath);
		if (!ImageFormatSniffer.IsDecodedBySkia(await ReadHeader(inputStream, cancellationToken)))
		{
			return null;
		}
		var bytes = new byte[inputStream.Length];
		await inputStream.ReadExactlyAsync(bytes, cancellationToken);
		return bytes;
	}

	/// <summary>
	/// Reads the leading bytes <see cref="ImageFormatSniffer"/> needs, and goes back to the start of the stream.
	/// </summary>
	private static async Task<byte[]> ReadHeader(Stream inputStream, CancellationToken cancellationToken)
	{
		var header = new byte[ImageFormatSniffer.HeaderLength];
		var headerLength = await inputStream.ReadAtLeastAsync(header, header.Length, false, cancellationToken);
		inputStream.Seek(0, SeekOrigin.Begin);
		return header[..headerLength];
	}

	/// <summary>
	/// Renders the first frame, in the sRGB color space and without any metadata. Null when SkiaSharp can't decode the image, or has no native library on this platform.
	/// </summary>
	private PhotoImageResult? RenderWithSkia(byte[] encoded, string relativePath, int size, bool cropSquare, int jpegQuality, CancellationToken cancellationToken)
	{
		try
		{
			using var data = SKData.CreateCopy(encoded);
			using var codec = SKCodec.Create(data);
			if (codec == null)
			{
				_logger.LogDebug("SkiaSharp can't read {RelativePath}, falling back to ImageMagick", relativePath);
				return null;
			}
			if (IsTooLarge(codec.Info.Width, codec.Info.Height))
			{
				return TooLarge(relativePath, codec.Info.Width, codec.Info.Height);
			}

			var origin = codec.EncodedOrigin;
			var isTransposed = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
			var (width, height) = isTransposed ? (codec.Info.Height, codec.Info.Width) : (codec.Info.Width, codec.Info.Height);
			// The size of the whole image once scaled, and of the part of it that is kept.
			var scale = cropSquare ? Math.Max((double)size / width, (double)size / height) : Math.Min(1, Math.Min((double)size / width, (double)size / height));
			var (scaledWidth, scaledHeight) = (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
			var (outputWidth, outputHeight) = cropSquare ? (size, size) : (scaledWidth, scaledHeight);

			// JPEG decodes to a fraction of its size much faster, in less memory. Twice the output size is kept for the resampling below.
			var decodeSize = scale < 0.5 ? codec.GetScaledDimensions((float)(scale * 2)) : codec.Info.Size;
			using var colorSpace = SKColorSpace.CreateSrgb();
			using var decoded = new SKBitmap(new SKImageInfo(decodeSize.Width, decodeSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace));
			var decodeResult = codec.GetPixels(decoded.Info, decoded.GetPixels());
			if (decodeResult is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
			{
				_logger.LogDebug("SkiaSharp can't decode {RelativePath} ({Result}), falling back to ImageMagick", relativePath, decodeResult);
				return null;
			}
			cancellationToken.ThrowIfCancellationRequested();

			using var surface = SKSurface.Create(new SKImageInfo(outputWidth, outputHeight, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace));
			surface.Canvas.Clear(SKColors.Black);
			surface.Canvas.Translate((outputWidth - scaledWidth) / 2f, (outputHeight - scaledHeight) / 2f);
			surface.Canvas.Concat(OrientationMatrix(origin, scaledWidth, scaledHeight));
			var target = isTransposed ? new SKRect(0, 0, scaledHeight, scaledWidth) : new SKRect(0, 0, scaledWidth, scaledHeight);
			using var reduced = Halve(decoded, (int)target.Width, (int)target.Height);
			using var image = SKImage.FromBitmap(reduced ?? decoded);
			surface.Canvas.DrawImage(image, target, new SKSamplingOptions(scale < 1 ? SKCubicResampler.CatmullRom : SKCubicResampler.Mitchell));

			using var output = surface.Snapshot();
			using var jpeg = output.Encode(SKEncodedImageFormat.Jpeg, jpegQuality);
			return PhotoImageResult.Success(jpeg.ToArray(), JpegMimeType);
		}
		catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or BadImageFormatException)
		{
			_logger.LogWarning(ex, "SkiaSharp native library is not available on this platform, falling back to ImageMagick for {RelativePath}", relativePath);
			return null;
		}
	}

	/// <summary>
	/// Halves the bitmap while it stays at least as large as the target, as the cubic resampling that follows skips pixels when it reduces an image to less than half.
	/// Null when the bitmap is less than twice as large already.
	/// </summary>
	private static SKBitmap? Halve(SKBitmap bitmap, int targetWidth, int targetHeight)
	{
		SKBitmap? reduced = null;
		var (width, height) = (bitmap.Width / 2, bitmap.Height / 2);
		while (width >= targetWidth && height >= targetHeight)
		{
			var half = (reduced ?? bitmap).Resize(new SKSizeI(width, height), new SKSamplingOptions(SKFilterMode.Linear));
			reduced?.Dispose();
			reduced = half;
			(width, height) = (width / 2, height / 2);
		}
		return reduced;
	}

	/// <summary>
	/// Turns the stored pixels upright, as the EXIF orientation tells. Width and height are those of the upright image.
	/// </summary>
	private static SKMatrix OrientationMatrix(SKEncodedOrigin origin, float width, float height) => origin switch
	{
		SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
		SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
		SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
		SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
		SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
		SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
		SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
		_ => SKMatrix.Identity,
	};

	/// <summary>
	/// SkiaSharp has no HEIC/HEIF decoder; ImageMagick (bundled native libraries with libheif) covers those formats.
	/// </summary>
	private async Task<PhotoImageResult> RenderWithImageMagick(string fullPath, string relativePath, int size, bool cropSquare, int jpegQuality, CancellationToken cancellationToken)
	{
		try
		{
			await using var inputStream = _fileSystem.File.OpenRead(fullPath);
			var format = ImageFormatSniffer.Detect(await ReadHeader(inputStream, cancellationToken));
			if (format == null)
			{
				return PhotoImageResult.Failure(PhotoImageStatus.UnsupportedFormat, $"Unsupported image format (cannot inline): {relativePath}");
			}

			// Ping reads the dimensions from the header without decoding the pixels.
			var readSettings = new MagickReadSettings { Format = format.Value };
			using (var probe = new MagickImage())
			{
				probe.Ping(inputStream, readSettings);
				if (IsTooLarge(probe.Width, probe.Height))
				{
					return TooLarge(relativePath, probe.Width, probe.Height);
				}
			}
			inputStream.Seek(0, SeekOrigin.Begin);

			using var image = new MagickImage();
			await image.ReadAsync(inputStream, readSettings, cancellationToken);

			image.AutoOrient();
			var targetSize = (uint)size;
			if (cropSquare)
			{
				image.Resize(new MagickGeometry(targetSize, targetSize) { FillArea = true });
				image.Crop(targetSize, targetSize, Gravity.Center);
				image.ResetPage();
			}
			else if (image.Width > targetSize || image.Height > targetSize)
			{
				image.Resize(new MagickGeometry(targetSize, targetSize));
			}

			image.Strip();
			image.Quality = (uint)jpegQuality;
			using var outputStream = new MemoryStream();
			await image.WriteAsync(outputStream, MagickFormat.Jpeg, cancellationToken);
			return PhotoImageResult.Success(outputStream.ToArray(), JpegMimeType);
		}
		catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
		{
			return FileNotFound(relativePath);
		}
		catch (MagickException ex)
		{
			_logger.LogWarning(ex, "Unsupported image format, cannot render {RelativePath}", relativePath);
			return PhotoImageResult.Failure(PhotoImageStatus.UnsupportedFormat, $"Unsupported image format (cannot inline): {relativePath}");
		}
		catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or BadImageFormatException)
		{
			// Magick.NET ships native libraries for most platforms, but not all (for example macOS on Intel).
			_logger.LogWarning(ex, "ImageMagick native library is not available on this platform, cannot render {RelativePath}", relativePath);
			return PhotoImageResult.Failure(PhotoImageStatus.UnsupportedFormat, $"Unsupported image format on this platform (cannot inline): {relativePath}");
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.LogWarning(ex, "Failed to load image {RelativePath}", relativePath);
			return PhotoImageResult.Failure(PhotoImageStatus.LoadFailed, $"Failed to load image: {relativePath}");
		}
	}
}

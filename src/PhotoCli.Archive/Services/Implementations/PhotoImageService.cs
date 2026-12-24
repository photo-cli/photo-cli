using System.IO.Abstractions;
using ImageMagick;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace PhotoCli.Archive.Services.Implementations;

public class PhotoImageService : IPhotoImageService
{
	private const string JpegMimeType = "image/jpeg";

	/// <summary>
	/// Largest image (width × height) rendered, checked from the file header before decoding: 200 megapixels covers the largest camera sensors and moderate
	/// panoramas. A larger image, or a small file declaring huge dimensions (a decompression bomb), would take gigabytes of memory to decode.
	/// </summary>
	internal const long MaxPixelCount = 200_000_000;

	/// <summary>
	/// Only the decoders photos need. Other ImageSharp decoders (TIFF and others) are left out to keep the parsing surface small,
	/// those files go to ImageMagick with an explicit format. Only the first frame of an animated image (GIF, WebP, PNG) is decoded: it is the one rendered,
	/// and the only one <see cref="MaxPixelCount"/> is checked against.
	/// </summary>
	private static readonly DecoderOptions ImageSharpDecoderOptions = new()
	{
		Configuration = new Configuration(new JpegConfigurationModule(), new PngConfigurationModule(), new WebpConfigurationModule(), new GifConfigurationModule(),
			new BmpConfigurationModule()),
		MaxFrames = 1,
	};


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
			await using var inputStream = _fileSystem.File.OpenRead(fullPath);
			var imageInfo = await Image.IdentifyAsync(ImageSharpDecoderOptions, inputStream, cancellationToken);
			if (IsTooLarge(imageInfo.Width, imageInfo.Height))
			{
				return TooLarge(relativePath, imageInfo.Width, imageInfo.Height);
			}
			inputStream.Seek(0, SeekOrigin.Begin);
			using var image = await Image.LoadAsync(ImageSharpDecoderOptions, inputStream, cancellationToken);

			image.Mutate(x => x.AutoOrient());
			if (cropSquare)
			{
				image.Mutate(x => x.Resize(new ResizeOptions
				{
					Size = new Size(size, size),
					Mode = ResizeMode.Crop,
				}));
			}
			else if (image.Width > size || image.Height > size)
			{
				image.Mutate(x => x.Resize(new ResizeOptions
				{
					Size = new Size(size, size),
					Mode = ResizeMode.Max,
				}));
			}

			// Orientation is applied to the pixels, the remaining metadata (GPS, camera) is not needed on a downscaled copy.
			image.Metadata.ExifProfile = null;
			image.Metadata.XmpProfile = null;
			image.Metadata.IptcProfile = null;

			using var outputStream = new MemoryStream();
			await image.SaveAsJpegAsync(outputStream, new JpegEncoder { Quality = jpegQuality }, cancellationToken);
			return PhotoImageResult.Success(outputStream.ToArray(), JpegMimeType);
		}
		catch (Exception ex) when (ex is ImageFormatException or NotSupportedException)
		{
			_logger.LogDebug(ex, "ImageSharp can't decode {RelativePath}, falling back to ImageMagick", relativePath);
			return await RenderWithImageMagick(fullPath, relativePath, size, cropSquare, jpegQuality, cancellationToken);
		}
		catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
		{
			// Removed after the Exists check.
			return FileNotFound(relativePath);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// I/O and processing errors, and any other failure (for example InvalidMemoryOperationException): one photo must not fail a whole batch.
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
	/// ImageSharp has no HEIC/HEIF decoder; ImageMagick (bundled native libraries with libheif) covers those formats.
	/// </summary>
	private async Task<PhotoImageResult> RenderWithImageMagick(string fullPath, string relativePath, int size, bool cropSquare, int jpegQuality, CancellationToken cancellationToken)
	{
		try
		{
			await using var inputStream = _fileSystem.File.OpenRead(fullPath);
			var header = new byte[ImageFormatSniffer.HeaderLength];
			var headerLength = await inputStream.ReadAtLeastAsync(header, header.Length, false, cancellationToken);
			var format = ImageFormatSniffer.Detect(header.AsSpan(0, headerLength));
			if (format == null)
			{
				return PhotoImageResult.Failure(PhotoImageStatus.UnsupportedFormat, $"Unsupported image format (cannot inline): {relativePath}");
			}
			inputStream.Seek(0, SeekOrigin.Begin);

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

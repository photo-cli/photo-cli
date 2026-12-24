namespace PhotoCli.Archive.Services.Contracts;

/// <summary>
/// Loads a photo from the archive path and downscales / re-encodes it as JPEG for inline delivery (MCP), or for applications that render thumbnails and previews.
/// </summary>
public interface IPhotoImageService
{
	/// <summary>
	/// Downscales the photo to fit in <paramref name="maxDimension"/> × <paramref name="maxDimension"/> pixels; a smaller photo keeps its size.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDimension"/> isn't positive, or <paramref name="jpegQuality"/> isn't within 1..100.</exception>
	Task<PhotoImageResult> LoadAndResize(string relativePath, int maxDimension, int jpegQuality, CancellationToken cancellationToken = default);

	/// <summary>
	/// Scales the photo to cover <paramref name="size"/> × <paramref name="size"/> pixels and crops the center square; a smaller photo is upscaled.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> isn't positive, or <paramref name="jpegQuality"/> isn't within 1..100.</exception>
	Task<PhotoImageResult> LoadAndCropSquare(string relativePath, int size, int jpegQuality, CancellationToken cancellationToken = default);
}

namespace PhotoCli.Archive.Services.Contracts;

/// <summary>
/// Loads a photo from the archive path and downscales / re-encodes it as JPEG for inline delivery (MCP) or web renditions (serve).
/// </summary>
public interface IPhotoImageService
{
	Task<PhotoImageResult> LoadAndResize(string relativePath, int maxDimension, int jpegQuality, CancellationToken cancellationToken = default);

	Task<PhotoImageResult> LoadAndCropSquare(string relativePath, int size, int jpegQuality, CancellationToken cancellationToken = default);
}

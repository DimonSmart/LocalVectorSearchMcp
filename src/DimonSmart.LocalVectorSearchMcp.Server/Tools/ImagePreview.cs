using DimonSmart.LocalVectorSearchMcp.Core.Workspaces;
using SkiaSharp;

namespace DimonSmart.LocalVectorSearchMcp.Server.Tools;

internal sealed record ImagePreviewResult(
    byte[] Data,
    string MimeType,
    int OriginalWidth,
    int OriginalHeight,
    int PreviewWidth,
    int PreviewHeight);

internal static class ImagePreview
{
    private const long MaxDecodedBytes = 128L * 1024 * 1024;

    public static ImagePreviewResult Create(byte[] source, int maxWidth, int maxHeight)
    {
        if (maxWidth <= 0 || maxHeight <= 0)
            throw new WorkspaceImageException("Preview dimensions must be positive.");

        try
        {
            using var sourceData = SKData.CreateCopy(source);
            using var codec = SKCodec.Create(sourceData);
            if (codec is null)
                throw new InvalidDataException("Unsupported image data.");

            var info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0
                || 4L * info.Width * info.Height > MaxDecodedBytes)
                throw new WorkspaceImageException("Image exceeds the preview decoding memory limit.");

            var ratio = Math.Min(1d,
                Math.Min((double)maxWidth / info.Width, (double)maxHeight / info.Height));
            var width = Math.Clamp((int)Math.Floor(info.Width * ratio), 1, info.Width);
            var height = Math.Clamp((int)Math.Floor(info.Height * ratio), 1, info.Height);

            using var original = SKBitmap.Decode(codec);
            if (original is null)
                throw new InvalidDataException("Image cannot be decoded.");

            using var resized = width == info.Width && height == info.Height
                ? null
                : original.Resize(
                    new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            if (resized is null && (width != info.Width || height != info.Height))
                throw new InvalidDataException("Image could not be resized.");

            using var image = SKImage.FromBitmap(resized ?? original);
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
            if (encoded is null)
                throw new InvalidDataException("Image could not be encoded.");

            return new ImagePreviewResult(
                encoded.ToArray(), "image/png", info.Width, info.Height, width, height);
        }
        catch (Exception exception) when (
            exception is not WorkspaceImageException
                and not OutOfMemoryException
                and not OperationCanceledException)
        {
            throw new WorkspaceImageException(
                "The image could not be decoded for preview.", "UNSUPPORTED_FORMAT");
        }
    }
}

using System.ComponentModel;
using System.Text.Json;
using DimonSmart.LocalVectorSearchMcp.Core.KnowledgeBases;
using DimonSmart.LocalVectorSearchMcp.Core.Workspaces;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DimonSmart.LocalVectorSearchMcp.Server.Tools;

[McpServerToolType]
public sealed class WorkspaceImageMcpTools(
    IWorkspaceImageService images,
    IWorkspaceImageMoveService imageMoves)
{
    [McpServerTool(
        Name = "kb_save_image",
        UseStructuredContent = true,
        OutputSchemaType = typeof(ImageSaveResponse))]
    [McpMeta("openai/fileParams", JsonValue = """["file"]""")]
    [Description(
        "Saves a PNG, JPEG, WebP, or GIF supplied through the client-supported OpenAI file-parameter mechanism or raw Base64 inside knowledgeBase.root (by default images/). " +
        "Supply exactly one of file or contentBase64 (raw Base64 or data URI). " +
        "Requires knowledgeBase.allowWrites=true and never overwrites an existing image.")]
    public async Task<CallToolResult> SaveImageAsync(
        [Description(
            "Actual image file reference supplied through the client's OpenAI file-parameter mechanism. " +
            "Do not provide arbitrary text, raw Base64, or a data URI.")]
        OpenAiFileParameter? file = null,
        CancellationToken cancellationToken = default,
        [Description(
            "Optional explicit portable basename for the saved image. Directories are not allowed.")]
        string? fileName = null,
        [Description(
            "Optional alt text used to build the returned Markdown image reference.")]
        string? altText = null,
        [Description("Optional exact root-relative destination including the image file name. Cannot be combined with fileName.")]
        string? targetPath = null,
        [Description("Image bytes as raw Base64 or a Base64 data URI; mutually exclusive with file.")]
        string? contentBase64 = null,
        [Description("Optional image MIME type for contentBase64.")]
        string? contentType = null)
    {
        if ((file is null) == (contentBase64 is null))
            return Error("Supply exactly one of file or contentBase64.");
        if (file is not null && contentType is not null)
            return Error("contentType is only supported with contentBase64.");
        if (file is not null && string.IsNullOrWhiteSpace(file.DownloadUrl))
        {
            return Error(
                "The file parameter does not contain download_url.");
        }

        if (file is not null && string.IsNullOrWhiteSpace(file.FileId))
        {
            return Error(
                "The file parameter does not contain file_id.");
        }

        try
        {
            var response = await images.SaveAsync(
                new SaveImageRequest(
                    file?.DownloadUrl,
                    file?.MimeType ?? contentType,
                    file?.FileName,
                    fileName,
                    altText,
                    targetPath,
                    contentBase64),
                cancellationToken);
            return Structured(response);
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException
                or KnowledgeBaseAccessException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    [McpServerTool(
        Name = "kb_list_images",
        UseStructuredContent = true,
        OutputSchemaType = typeof(ImageListResponse))]
    [Description(
        "Lists supported images recursively under knowledgeBase.root, excluding Git and index files; cursor pagination defaults to 50.")]
    public async Task<CallToolResult> ListImagesAsync(
        CancellationToken cancellationToken,
        [Description("Opaque cursor returned by the previous page.")]
        string? cursor = null,
        [Description(
            "Page size from 1 to 200. Defaults to 50.")]
        int? pageSize = null)
    {
        try
        {
            var response = await images.ListAsync(
                cursor,
                pageSize,
                cancellationToken);
            return Structured(response);
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException
                or KnowledgeBaseAccessException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    [McpServerTool(Name = "kb_load_image")]
    [Description(
        "Returns the original image bytes as an MCP image content block when full resolution or original file data is needed, followed by JSON metadata (path, mimeType, bytes, sha256). GIF is an existing compatibility exception: a PNG of its first frame is supplied. For viewing, editorial analysis, and illustration comparisons prefer kb_load_image_preview. No JSON outputSchema.")]
    public async Task<CallToolResult> LoadImageAsync(
        [Description(
            "Root-relative image path, for example chapters/diagram.png.")]
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var loaded = await images.LoadAsync(
                path,
                cancellationToken);
            var metadataJson = JsonSerializer.Serialize(
                loaded.Metadata,
                JsonOptions.Default);
            // GIF image blocks are not reliably exposed by every MCP client.
            // Supply a PNG preview of the first frame without modifying the file.
            var isGif = loaded.Metadata.MimeType == "image/gif";
            var imageBytes = isGif
                ? GifPreview.CreatePng(loaded.Data)
                : loaded.Data;
            var imageMimeType = isGif
                ? "image/png"
                : loaded.Metadata.MimeType;
            return new CallToolResult
            {
                Content =
                [
                    ImageContentBlock.FromBytes(
                        imageBytes,
                        imageMimeType),
                    new TextContentBlock
                    {
                        Text = metadataJson
                    }
                ]
            };
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException
                or KnowledgeBaseAccessException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    [McpServerTool(Name = "kb_load_image_preview")]
    [Description(
        "Preferred image tool for viewing, editorial analysis, and comparing illustrations. Returns a resized in-memory PNG MCP image content block followed by JSON metadata. Preserves aspect ratio, never upscales, and never modifies or creates image files. Use kb_load_image instead when original resolution or original file bytes are required.")]
    public async Task<CallToolResult> LoadImagePreviewAsync(
        [Description("Root-relative image path, for example chapters/diagram.png.")]
        string path,
        CancellationToken cancellationToken,
        [Description("Maximum preview width in pixels (default 1024).")]
        int maxWidth = 1024,
        [Description("Maximum preview height in pixels (default 1024).")]
        int maxHeight = 1024)
    {
        if (maxWidth <= 0 || maxHeight <= 0)
            return Error("maxWidth and maxHeight must be positive.");

        try
        {
            var loaded = await images.LoadAsync(path, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var preview = ImagePreview.Create(loaded.Data, maxWidth, maxHeight);
            cancellationToken.ThrowIfCancellationRequested();
            var metadata = JsonSerializer.Serialize(
                new
                {
                    path = loaded.Metadata.Path,
                    isPreview = true,
                    originalWidth = preview.OriginalWidth,
                    originalHeight = preview.OriginalHeight,
                    previewWidth = preview.PreviewWidth,
                    previewHeight = preview.PreviewHeight,
                    originalBytes = loaded.Metadata.Bytes,
                    previewBytes = preview.Data.LongLength,
                    mimeType = preview.MimeType
                });
            return new CallToolResult
            {
                Content =
                [
                    ImageContentBlock.FromBytes(preview.Data, preview.MimeType),
                    new TextContentBlock { Text = metadata }
                ]
            };
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException or KnowledgeBaseAccessException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    [McpServerTool(
        Name = "kb_delete_image",
        UseStructuredContent = true,
        OutputSchemaType = typeof(ImageDeleteResponse))]
    [Description(
        "Deletes one supported binary image under knowledgeBase.root without checking or changing Markdown references, index or parent directories. Requires allowWrites=true.")]
    public async Task<CallToolResult> DeleteImageAsync(
        [Description(
            "Root-relative image file path.")]
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await images.DeleteAsync(
                path,
                cancellationToken);
            return Structured(response);
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException
                or KnowledgeBaseAccessException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    [McpServerTool(
        Name = "kb_move_image",
        UseStructuredContent = true,
        OutputSchemaType = typeof(ImageMoveResponse))]
    [Description(
        "Moves a supported image only within the configured knowledgeBase.root. " +
        "Paths outside the configured root are never allowed. " +
        "Never updates Markdown references or the index, and never overwrites an existing target. Repair links separately with kb_patch.")]
    public async Task<CallToolResult> MoveImageAsync(
        [Description(
            "Binary image move using root-relative sourcePath and targetPath; optional expectedSha256 checks for source changes.")]
        MoveImageRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await imageMoves.MoveAsync(
                request,
                cancellationToken);
            return Structured(response);
        }
        catch (Exception exception) when (
            exception is WorkspaceImageException
                or KnowledgeBaseAccessException
                or DocumentConflictException)
        {
            return ToolErrors.FromException(exception);
        }
    }

    private static CallToolResult Structured<T>(T response)
    {
        var json = JsonSerializer.Serialize(
            response,
            JsonOptions.Default);
        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock
                {
                    Text = json
                }
            ],
            StructuredContent = JsonSerializer.SerializeToElement(
                response,
                JsonOptions.Default)
        };
    }

    private static CallToolResult Error(string message)
        => ToolErrors.Create("INVALID_ARGUMENT", message);
}

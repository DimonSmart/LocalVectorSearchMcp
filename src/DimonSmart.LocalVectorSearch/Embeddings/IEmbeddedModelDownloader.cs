namespace DimonSmart.LocalVectorSearch.Embeddings;

public sealed record EmbeddedModelFile(string FileName, Uri DownloadUri, long Size, string Sha256);

public sealed record EmbeddedModelDownloadProgress(string FileName, long BytesReceived, long TotalBytes);

/// <summary>Supplies a pinned model asset to a caller-owned temporary stream. The cache verifies all supplied bytes.</summary>
public interface IEmbeddedModelDownloader
{
    Task DownloadAsync(EmbeddedModelFile file, Stream destination,
        IProgress<EmbeddedModelDownloadProgress>? progress, CancellationToken cancellationToken);
}

internal sealed class HttpEmbeddedModelDownloader : IEmbeddedModelDownloader
{
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    public async Task DownloadAsync(EmbeddedModelFile file, Stream destination,
        IProgress<EmbeddedModelDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new(file.FileName, 0, file.Size));
        using var response = await Client.GetAsync(file.DownloadUri,
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[128 * 1024];
        long received = 0;
        long lastReported = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            received += count;
            if (received > file.Size)
                throw new IOException("Unexpected model file size.");
            await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            if (received - lastReported >= 4 * 1024 * 1024 || received == file.Size)
            {
                progress?.Report(new(file.FileName, received, file.Size));
                lastReported = received;
            }
        }
    }
}

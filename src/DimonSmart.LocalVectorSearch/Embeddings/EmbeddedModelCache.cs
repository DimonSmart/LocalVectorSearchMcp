using System.Security.Cryptography;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;

namespace DimonSmart.LocalVectorSearch.Embeddings;

internal static class EmbeddedModelCache
{
    internal const string Revision = "761b726dd34fb83930e26aab4e9ac3899aa1fa78";
    private const string Source = "https://huggingface.co/Xenova/multilingual-e5-small/resolve/" + Revision + "/";
    private static readonly EmbeddedModelFile[] Files =
    [
        new("model_quantized.onnx", new Uri(Source + "onnx/model_quantized.onnx?download=true"), 118308185,
            "f80102d3f2a1229f387d3c81909990d8945513e347b0eab049f7de3c6f98c193"),
        new("sentencepiece.bpe.model", new Uri(Source + "sentencepiece.bpe.model?download=true"), 5069051,
            "cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865")
    ];

    internal static string DefaultDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(root))
                throw new EmbeddingProviderException("No local application data directory is available for the embedded model.");
            return Path.Combine(root, "DimonSmart", "LocalVectorSearch", "models", Revision);
        }
    }

    internal static async Task EnsureAsync(string directory, IEmbeddedModelDownloader? downloader,
        IProgress<EmbeddedModelDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        // A pre-provisioned, verified model can even live in a read-only directory.
        if (downloader is null)
        {
            foreach (var file in Files)
                if (!await IsValidAsync(Path.Combine(directory, file.FileName), file.Size, file.Sha256, cancellationToken))
                    throw new EmbeddingProviderException($"Embedded model file {file.FileName} is missing or invalid; downloading is disabled.");
            return;
        }

        Directory.CreateDirectory(directory);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var token = timeout.Token;
        // A shared cache may be prepared by multiple processes simultaneously.
        await using var modelLock = await AcquireLockAsync(Path.Combine(directory, ".download.lock"), token);
        foreach (var file in Files)
            await EnsureFileAsync(directory, file, downloader, progress, token);
    }

    private static async Task<FileStream> AcquireLockAsync(string path, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                await Task.Delay(250, cancellationToken);
            }
        }
    }

    private static async Task EnsureFileAsync(string directory, EmbeddedModelFile file, IEmbeddedModelDownloader downloader,
        IProgress<EmbeddedModelDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, file.FileName);
        if (await IsValidAsync(path, file.Size, file.Sha256, cancellationToken))
            return;

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await using (var output = File.Create(temp))
                await downloader.DownloadAsync(file, output, progress, cancellationToken);

            if (!await IsValidAsync(temp, file.Size, file.Sha256, cancellationToken))
                throw new IOException("Embedded model checksum verification failed.");
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    private static async Task<bool> IsValidAsync(string path, long size, string sha256, CancellationToken cancellationToken)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != size)
            return false;
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}

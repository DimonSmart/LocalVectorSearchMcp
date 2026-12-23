using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace DimonSmart.LocalVectorSearch.Embeddings;

/// <summary>CPU inference using one supported, pinned embedded model without an embedding server.</summary>
public sealed class EmbeddedEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    private readonly EmbeddedModelDefinition model;
    private readonly string cacheDirectory;
    private readonly IEmbeddedModelDownloader? downloader;
    private readonly IProgress<EmbeddedModelDownloadProgress>? progress;
    private readonly SemaphoreSlim gate = new(1, 1);
    private InferenceSession? session;
    private SentencePieceTokenizer? tokenizer;

    /// <summary>The default profile, retained for consumers of the original E5-only API.</summary>
    public static EmbeddingProfile Profile { get; } = ProfileFor(EmbeddedModels.DefaultName);

    public static IReadOnlyList<EmbeddedModelDefinition> AvailableModels => EmbeddedModels.All;

    public static EmbeddingProfile ProfileFor(string modelName)
    {
        var definition = EmbeddedModels.Get(modelName);
        return new EmbeddingProfile(definition.Identity, definition.Dimensions, definition.BatchSize);
    }

    public EmbeddedModelDefinition Model => model;
    public EmbeddingProfile ModelProfile => ProfileFor(model.Name);

    public static EmbeddedEmbeddingProvider Create(string modelName, string? cacheDirectory = null,
        IProgress<EmbeddedModelDownloadProgress>? progress = null, bool allowDownload = true,
        IEmbeddedModelDownloader? downloader = null)
        => new(EmbeddedModels.Get(modelName), cacheDirectory, progress, allowDownload, downloader);

    public EmbeddedEmbeddingProvider(string? cacheDirectory = null, IProgress<EmbeddedModelDownloadProgress>? progress = null,
        bool allowDownload = true, IEmbeddedModelDownloader? downloader = null)
        : this(EmbeddedModels.Get(EmbeddedModels.DefaultName), cacheDirectory, progress, allowDownload, downloader)
    {
    }

    private EmbeddedEmbeddingProvider(EmbeddedModelDefinition model, string? cacheDirectory,
        IProgress<EmbeddedModelDownloadProgress>? progress, bool allowDownload, IEmbeddedModelDownloader? downloader)
    {
        this.model = model;
        this.cacheDirectory = Path.GetFullPath(cacheDirectory ?? EmbeddedModelCache.DefaultDirectory(model));
        this.progress = progress;
        this.downloader = allowDownload ? downloader ?? new HttpEmbeddedModelDownloader() : null;
    }

    /// <summary>Download and verify the pinned model if absent; reuse it offline otherwise.</summary>
    public async Task PrepareAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await PrepareCoreAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<IReadOnlyList<EmbeddingVector>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        => EmbedAsync(texts, model.DocumentPrefix, cancellationToken);

    public async Task<EmbeddingVector> EmbedQueryAsync(string text, CancellationToken cancellationToken)
        => (await EmbedAsync([text], model.QueryPrefix, cancellationToken)).Single();

    private async Task PrepareCoreAsync(CancellationToken cancellationToken)
    {
        if (session is not null)
            return;
        try
        {
            await EmbeddedModelCache.EnsureAsync(model, cacheDirectory, downloader, progress, cancellationToken);
            using var modelStream = File.OpenRead(Path.Combine(cacheDirectory, "sentencepiece.bpe.model"));
            tokenizer = SentencePieceTokenizer.Create(modelStream, addBeginningOfSentence: false, addEndOfSentence: false);
            using var options = new SessionOptions
            {
                IntraOpNumThreads = Math.Min(4, Environment.ProcessorCount),
                InterOpNumThreads = 1
            };
            session = new InferenceSession(Path.Combine(cacheDirectory, model.ModelFileName), options);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException
            or OperationCanceledException or OnnxRuntimeException or DllNotFoundException or TypeInitializationException
            or ArgumentException)
        {
            throw new EmbeddingProviderException($"Embedded model {model.Name} is unavailable. Check network access, model cache and local ONNX runtime.", ex);
        }
    }

    private async Task<IReadOnlyList<EmbeddingVector>> EmbedAsync(IReadOnlyList<string> texts, string prefix, CancellationToken cancellationToken)
    {
        if (texts.Count == 0)
            return [];
        await gate.WaitAsync(cancellationToken);
        try
        {
            await PrepareCoreAsync(cancellationToken);
            var results = new List<EmbeddingVector>(texts.Count);
            // Bound inference memory independently of the caller's batch size.
            foreach (var batch in texts.Chunk(model.BatchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.AddRange(Infer(batch, prefix, cancellationToken));
            }
            return results;
        }
        catch (OnnxRuntimeException ex)
        {
            throw new EmbeddingProviderException($"Embedded model {model.Name} inference failed.", ex);
        }
        finally
        {
            gate.Release();
        }
    }

    private IReadOnlyList<EmbeddingVector> Infer(string[] texts, string prefix, CancellationToken cancellationToken)
    {
        // XLM-R reserves <s>=0, <pad>=1, </s>=2, <unk>=3. SentencePiece's ordinary ids are offset by one.
        var tokens = texts.Select(text => new long[] { 0 }.Concat(tokenizer!.EncodeToIds(prefix + text)
            .Take(model.MaxTokens - 2).Select(id => id == 0 ? 3L : id + 1L)).Append(2).ToArray()).ToArray();
        var width = tokens.Max(t => t.Length);
        var ids = new DenseTensor<long>([texts.Length, width]);
        var mask = new DenseTensor<long>([texts.Length, width]);
        for (var row = 0; row < texts.Length; row++)
            for (var col = 0; col < width; col++)
            {
                ids[row, col] = col < tokens[row].Length ? tokens[row][col] : 1;
                mask[row, col] = col < tokens[row].Length ? 1 : 0;
            }
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", ids),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask)
        };
        if (session!.InputMetadata.ContainsKey("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>([texts.Length, width])));

        using var output = session.Run(inputs, [model.OutputName]);
        cancellationToken.ThrowIfCancellationRequested();
        var hidden = output.Single(v => v.Name == model.OutputName).AsTensor<float>();
        var vectors = new List<EmbeddingVector>(texts.Length);
        for (var row = 0; row < texts.Length; row++)
        {
            var vector = new float[model.Dimensions];
            if (model.PoolTokenEmbeddings)
            {
                for (var col = 0; col < tokens[row].Length; col++)
                    for (var dim = 0; dim < vector.Length; dim++)
                        vector[dim] += hidden[row, col, dim];
                // Unit-normalizing the sum is equivalent to normalizing the masked mean.
            }
            else
            {
                for (var dim = 0; dim < vector.Length; dim++)
                    vector[dim] = hidden[row, dim];
            }
            var norm = Math.Sqrt(vector.Sum(value => (double)value * value));
            if (!double.IsFinite(norm) || norm <= 0)
                throw new EmbeddingProviderException("Embedded model returned an invalid embedding.");
            for (var dim = 0; dim < vector.Length; dim++)
                vector[dim] = (float)(vector[dim] / norm);
            vectors.Add(new EmbeddingVector(vector));
        }
        return vectors;
    }

    public void Dispose()
    {
        session?.Dispose();
        gate.Dispose();
    }
}

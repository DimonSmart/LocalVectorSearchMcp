using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;

namespace DimonSmart.LocalVectorSearchMcp.Core.Embeddings;

public sealed record EmbeddedModelAsset(string FileName, Uri DownloadUri, long Size, string Sha256);

/// <summary>One supported, pinned CPU model. Identity includes the complete vector-space contract.</summary>
public sealed record EmbeddedModelDefinition(
    string Name,
    string DisplayName,
    string Identity,
    string Revision,
    int Dimensions,
    int BatchSize,
    int MaxTokens,
    string QueryPrefix,
    string DocumentPrefix,
    string ModelFileName,
    string OutputName,
    bool PoolTokenEmbeddings,
    IReadOnlyList<EmbeddedModelAsset> Files)
{
    public long DownloadBytes => Files.Sum(file => file.Size);
}

/// <summary>Supported built-in models; no model is downloaded by enumerating the catalog.</summary>
public static class EmbeddedModels
{
    public const string DefaultName = "multilingual-e5-small";
    public const string E5Identity = "e5-small:xenova-761b726d:quantized:mean-l2:512:v1";
    public const int E5Dimensions = 384;
    private const string E5Revision = "761b726dd34fb83930e26aab4e9ac3899aa1fa78";
    private const string BgeRevision = "4de13258303883538bd53b696b452bf8099f0858";
    private const string TokenizerHash = "cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865";

    public static IReadOnlyList<EmbeddedModelDefinition> All { get; } = Array.AsReadOnly(new EmbeddedModelDefinition[]
    {
        new(
            DefaultName, "Multilingual E5-small", E5Identity, E5Revision, E5Dimensions, 8, 512,
            "query: ", "passage: ", "model_quantized.onnx", "last_hidden_state", true,
            Array.AsReadOnly(new EmbeddedModelAsset[]
            {
                Asset("Xenova/multilingual-e5-small", E5Revision, "onnx/model_quantized.onnx", 118308185,
                    "f80102d3f2a1229f387d3c81909990d8945513e347b0eab049f7de3c6f98c193"),
                Asset("Xenova/multilingual-e5-small", E5Revision, "sentencepiece.bpe.model", 5069051, TokenizerHash)
            })),
        new(
            "bge-m3", "BGE-M3", "bge-m3:xenova-4de13258:sentences-quantized:l2:512:v1", BgeRevision, 1024, 4, 512,
            "", "", "sentence_transformers_quantized.onnx", "sentence_embedding", false,
            Array.AsReadOnly(new EmbeddedModelAsset[]
            {
                Asset("Xenova/bge-m3", BgeRevision, "onnx/sentence_transformers_quantized.onnx", 569871833,
                    "f3d37b38cb8d799cd3ff931dcb93282d7a1eedff216a6e88eb0ee95bab5533eb"),
                Asset("Xenova/bge-m3", BgeRevision, "sentencepiece.bpe.model", 5069051, TokenizerHash)
            }))
    });

    public static EmbeddedModelDefinition Get(string name)
        => All.FirstOrDefault(model => string.Equals(model.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationException("Unsupported embedded model. Available models: " + string.Join(", ", All.Select(model => model.Name)) + ".");

    private static EmbeddedModelAsset Asset(string repository, string revision, string path, long size, string sha256)
        => new(Path.GetFileName(path), new Uri($"https://huggingface.co/{repository}/resolve/{revision}/{path}?download=true"), size, sha256);
}

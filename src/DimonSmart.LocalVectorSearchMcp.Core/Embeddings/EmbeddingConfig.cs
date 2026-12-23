namespace DimonSmart.LocalVectorSearchMcp.Core.Embeddings;

public sealed record EmbeddingConfig
{
    public string Provider { get; init; } = "openai-compatible";
    public bool Enabled => Provider is "openai-compatible" or "custom" or "embedded";
    public const string EmbeddedModelIdentity = "e5-small:xenova-761b726d:quantized:mean-l2:512:v1";
    public const int EmbeddedDimensions = 384;
    public string EffectiveModel => Provider == "embedded" ? EmbeddedModelIdentity : Model;
    public int EffectiveDimensions => Provider == "embedded" ? EmbeddedDimensions : Dimensions ?? 1024;
    public bool AllowModelDownload { get; init; } = true;
    public string? ModelDirectory { get; init; }
    public string Endpoint { get; init; } = "http://localhost:11434/v1";
    public string ApiKey { get; init; } = "ollama";
    public string Model { get; init; } = "bge-m3:latest";
    public int? Dimensions { get; init; }
    public int BatchSize { get; init; } = 16;
    public bool AllowRemoteEndpoint { get; init; }
    public int TimeoutSeconds { get; init; } = 120;
}

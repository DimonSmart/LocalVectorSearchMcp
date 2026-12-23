namespace DimonSmart.LocalVectorSearchMcp.Core.Embeddings;

public sealed record EmbeddingConfig
{
    public string Provider { get; init; } = "openai-compatible";
    public bool Enabled => Provider is "openai-compatible" or "custom" or "embedded";
    public const string EmbeddedModelIdentity = EmbeddedModels.E5Identity;
    public const int EmbeddedDimensions = EmbeddedModels.E5Dimensions;
    public string EffectiveModel => Provider == "embedded" ? EmbeddedModels.Get(Model).Identity : Model;
    public int EffectiveDimensions => Provider == "embedded" ? EmbeddedModels.Get(Model).Dimensions : Dimensions ?? 1024;
    public bool AllowModelDownload { get; init; } = true;
    public string? ModelDirectory { get; init; }
    public string Endpoint { get; init; } = "http://localhost:11434/v1";
    public string ApiKey { get; init; } = "ollama";
    private string? model;
    public string Model
    {
        get => model ?? (Provider == "embedded" ? EmbeddedModels.DefaultName : "bge-m3:latest");
        init => model = value;
    }
    public int? Dimensions { get; init; }
    public int BatchSize { get; init; } = 16;
    public bool AllowRemoteEndpoint { get; init; }
    public int TimeoutSeconds { get; init; } = 120;
}

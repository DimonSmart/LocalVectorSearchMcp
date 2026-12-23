using DimonSmart.LocalVectorSearchMcp.Core.Markdown;
using DimonSmart.LocalVectorSearchMcp.Core.Search;

namespace DimonSmart.LocalVectorSearch;

public sealed record KnowledgeBaseOptions(string Root, string IndexPath)
{
    public IReadOnlyList<string> Include { get; init; } = ["**/*.md"];
    public IReadOnlyList<string> Exclude { get; init; } = [];
    public ChunkingConfig Chunking { get; init; } = new();
    public SearchConfig Search { get; init; } = new() { DefaultMode = SearchMode.Lexical };
    public EmbeddingProfile? Embedding { get; init; }
}

/// <summary>Stable identity of the vector space, including provider/model version if relevant.</summary>
public sealed record EmbeddingProfile(string ModelIdentity, int Dimensions, int BatchSize = 16);

using DimonSmart.LocalVectorSearchMcp.Core.Search;

namespace DimonSmart.LocalVectorSearch;

public sealed record RetrievedChunk(SearchResultItem Match, string Content);
public sealed record RetrievalResponse(IReadOnlyList<RetrievedChunk> Results, string? Warning);

namespace DimonSmart.LocalVectorSearchMcp.Core.Embeddings;

public interface IEmbeddingProvider
{
    // Document embeddings. Models that distinguish queries override EmbedQueryAsync.
    Task<IReadOnlyList<EmbeddingVector>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);

    async Task<EmbeddingVector> EmbedQueryAsync(string text, CancellationToken cancellationToken)
        => (await EmbedBatchAsync([text], cancellationToken)).Single();
}

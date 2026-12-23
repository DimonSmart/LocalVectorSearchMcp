using DimonSmart.LocalVectorSearch.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Configuration;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;
using DimonSmart.LocalVectorSearchMcp.Core.KnowledgeBases;
using DimonSmart.LocalVectorSearchMcp.Core.Markdown;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;
using DimonSmart.LocalVectorSearchMcp.Core.SemanticPointers;
using DimonSmart.LocalVectorSearchMcp.Core.Storage;
using DimonSmart.LocalVectorSearchMcp.Core.Workspaces;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Search;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Indexing;
using Microsoft.Extensions.DependencyInjection;

namespace DimonSmart.LocalVectorSearch;

/// <summary>A private, independently configured search index over a Markdown directory.</summary>
public sealed class KnowledgeBase : IAsyncDisposable
{
    private readonly ServiceProvider services;

    private KnowledgeBase(ServiceProvider services) => this.services = services;

    /// <summary>Open a base. Each independent root must have its own database path.</summary>
    public static KnowledgeBase Open(KnowledgeBaseOptions options, IEmbeddingProvider? embeddingProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Path.IsPathFullyQualified(options.Root) || !Path.IsPathFullyQualified(options.IndexPath))
            throw new ArgumentException("Root and index path must be absolute.", nameof(options));
        if ((options.Embedding is null) != (embeddingProvider is null))
            throw new ArgumentException("Specify both an embedding profile and provider, or neither.", nameof(options));
        if (embeddingProvider is EmbeddedEmbeddingProvider embedded &&
            (options.Embedding!.ModelIdentity != embedded.ModelProfile.ModelIdentity ||
             options.Embedding.Dimensions != embedded.ModelProfile.Dimensions))
            throw new ConfigurationException("Embedding profile must match the selected embedded model.");
        var embedding = options.Embedding is { } profile
            ? new EmbeddingConfig { Provider = "custom", Model = profile.ModelIdentity, Dimensions = profile.Dimensions, BatchSize = profile.BatchSize }
            : new EmbeddingConfig { Provider = "none" };
        var config = new LocalVectorSearchMcpConfig
        {
            KnowledgeBase = new KnowledgeBaseConfig { Root = Path.GetFullPath(options.Root), Include = options.Include.ToArray(), Exclude = options.Exclude.ToArray() },
            Storage = new StorageConfig { Path = Path.GetFullPath(options.IndexPath) },
            Embedding = embedding,
            Chunking = options.Chunking,
            Search = options.Search
        };
        ConfigValidator.Validate(config, allowCustomEmbeddingProvider: true);
        return new KnowledgeBase(new ServiceCollection()
            .AddLocalVectorSearch(config, embeddingProvider)
            .BuildServiceProvider());
    }

    public Task<ReindexResponse> ReindexAsync(ReindexRequest request, CancellationToken cancellationToken = default, IProgress<ReindexProgress>? progress = null)
        => services.GetRequiredService<IKnowledgeBaseIndexer>().ReindexAsync(request, cancellationToken, progress);

    public Task<bool> ReconcileAsync(string relativePath, CancellationToken cancellationToken = default)
        => services.GetRequiredService<IWorkspaceIndexSynchronizer>().ReconcileAsync(relativePath, cancellationToken);

    public async Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken = default)
    {
        var retrieved = await RetrieveAsync(request, cancellationToken);
        return new SearchResponse(retrieved.Results.Select(hit => hit.Match).ToList(), retrieved.Warning);
    }

    /// <summary>Retrieve complete indexed chunks, not just snippets or current source.</summary>
    public Task<RetrievalResponse> RetrieveAsync(SearchRequest request, CancellationToken cancellationToken = default)
        => services.GetRequiredService<IndexOperationGate>().RunAsync(async () =>
        {
            await services.GetRequiredService<IIndexInitializer>().InitializeAsync(cancellationToken);
            var manifest = services.GetRequiredService<IIndexManifestService>();
            if (await manifest.HasManifestAsync(cancellationToken))
            {
                var compatibility = await manifest.CheckCompatibilityAsync(cancellationToken);
                if (!compatibility.IsCompatible)
                    throw new IndexCompatibilityException("Index configuration changed. Reindex before searching.");
            }
            return await services.GetRequiredService<KnowledgeSearchService>().RetrieveAsync(request, cancellationToken);
        }, cancellationToken);

    public Task<StatusResponse> GetStatusAsync(CancellationToken cancellationToken = default)
        => services.GetRequiredService<IndexOperationGate>().RunAsync(async () =>
        {
            await services.GetRequiredService<IIndexInitializer>().InitializeAsync(cancellationToken);
            return await services.GetRequiredService<IIndexStatusReader>().GetStatusAsync(cancellationToken);
        }, cancellationToken);

    public Task<MarkdownSlice> ReadAsync(string path, string? pointer = null, int maxElements = 20, int maxBytes = 12000, CancellationToken cancellationToken = default)
        => services.GetRequiredService<ISemanticPointerReader>().ReadAsync(path, SemanticAnchorParser.Parse(pointer ?? "document"), maxElements, maxBytes, cancellationToken);

    public ValueTask DisposeAsync() => services.DisposeAsync();
}

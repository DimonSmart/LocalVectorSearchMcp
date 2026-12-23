using DimonSmart.LocalVectorSearchMcp.Core.Links;
using DimonSmart.LocalVectorSearch.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Links;
using DimonSmart.LocalVectorSearchMcp.Core.Configuration;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Markdown;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;
using DimonSmart.LocalVectorSearchMcp.Core.SemanticPointers;
using DimonSmart.LocalVectorSearchMcp.Core.Storage;
using DimonSmart.LocalVectorSearchMcp.Core.Workspaces;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Indexing;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Markdown;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Search;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Security;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.SemanticPointers;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace DimonSmart.LocalVectorSearch;

public static class SearchServiceRegistration
{
    // One root and index per service provider. Server hosting is registered separately.
    public static IServiceCollection AddLocalVectorSearch(
        this IServiceCollection services,
        LocalVectorSearchMcpConfig config,
        IEmbeddingProvider? embeddingProvider = null,
        IProgress<EmbeddedModelDownloadProgress>? modelDownloadProgress = null)
    {
        if (config.Embedding.Provider == "custom" && embeddingProvider is null)
            throw new ArgumentException("Custom embeddings require a provider.", nameof(embeddingProvider));
        if (embeddingProvider is not null && config.Embedding.Provider != "custom")
            throw new ArgumentException("An injected provider requires custom embedding configuration.", nameof(config));
        services.AddSingleton(config);
        services.AddSingleton<EmbeddingTextBuilder>();
        services.AddSingleton(sp => new MarkdownChunker(
            config.Chunking,
            sp.GetRequiredService<EmbeddingTextBuilder>()));
        services.AddSingleton<IMarkdownChunker>(
            sp => sp.GetRequiredService<MarkdownChunker>());
        services.AddSingleton<IMarkdownDocumentLoader, MarkdownDocumentLoader>();
        services.AddSingleton<IMarkdownElementParser, MarkdownElementParser>();
        services.AddSingleton<KnowledgeBasePathGuard>();
        services.AddSingleton<IndexOperationGate>();
        services.AddSingleton<InMemoryIndexSynchronizationState>();
        services.AddSingleton<IIndexSynchronizationState>(
            sp => sp.GetRequiredService<InMemoryIndexSynchronizationState>());
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<ILinkGraphService, SqliteLinkGraphService>();
        services.AddSingleton<SqliteSchemaInitializer>();
        services.AddSingleton<IIndexInitializer>(
            sp => sp.GetRequiredService<SqliteSchemaInitializer>());
        services.AddSingleton<SqliteIndexManifestService>();
        services.AddSingleton<IIndexManifestService>(
            sp => sp.GetRequiredService<SqliteIndexManifestService>());
        services.AddSingleton<SqliteDocumentDeletionService>();
        services.AddSingleton<SqliteDocumentIndexStore>();
        services.AddSingleton<IDocumentIndexStore>(
            sp => sp.GetRequiredService<SqliteDocumentIndexStore>());
        services.AddSingleton<SqliteSearchIndexReader>();
        services.AddSingleton<IChunkSearchDocumentReader>(
            sp => sp.GetRequiredService<SqliteSearchIndexReader>());
        services.AddSingleton<ISearchIndexStateReader>(
            sp => sp.GetRequiredService<SqliteSearchIndexReader>());
        services.AddSingleton<SourceMarkdownSliceReader>();
        services.AddSingleton<IMarkdownSliceReader>(
            sp => sp.GetRequiredService<SourceMarkdownSliceReader>());
        services.AddSingleton<SqliteIndexStatusReader>();
        services.AddSingleton<IIndexStatusReader>(
            sp => sp.GetRequiredService<SqliteIndexStatusReader>());
        services.AddSingleton<SqliteVectorIndexService>();
        services.AddSingleton<IVectorIndexService>(
            sp => sp.GetRequiredService<SqliteVectorIndexService>());
        services.AddSingleton<SqliteFullTextSearchService>();
        services.AddSingleton<IFullTextSearchService>(
            sp => sp.GetRequiredService<SqliteFullTextSearchService>());
        services.AddSingleton<IKnowledgeBaseIndexer, KnowledgeBaseIndexer>();
        services.AddSingleton<IWorkspaceIndexSynchronizer, WorkspaceIndexSynchronizer>();
        services.AddSingleton<KnowledgeSearchService>();
        services.AddSingleton<IKnowledgeSearchService>(sp => sp.GetRequiredService<KnowledgeSearchService>());
        services.AddSingleton<ISemanticPointerReader, SemanticPointerReader>();
        if (embeddingProvider is not null)
        {
            services.AddSingleton(embeddingProvider);
        }
        else if (config.Embedding.Provider == "embedded")
        {
            services.AddSingleton<IEmbeddingProvider>(_ => EmbeddedEmbeddingProvider.Create(config.Embedding.Model,
                cacheDirectory: config.Embedding.ModelDirectory, progress: modelDownloadProgress,
                allowDownload: config.Embedding.AllowModelDownload));
        }
        else if (config.Embedding.Enabled)
        {
            services
                .AddHttpClient<IEmbeddingProvider, OpenAiCompatibleEmbeddingProvider>(
                    client => client.Timeout =
                        TimeSpan.FromSeconds(config.Embedding.TimeoutSeconds))
                .RemoveAllLoggers();
        }
        else
        {
            services.AddSingleton<IEmbeddingProvider, DisabledEmbeddingProvider>();
        }
        return services;
    }
}

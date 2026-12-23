using DimonSmart.LocalVectorSearch;
using DimonSmart.LocalVectorSearch.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Configuration;
using DimonSmart.LocalVectorSearchMcp.IntegrationTests.Helpers;

namespace DimonSmart.LocalVectorSearchMcp.IntegrationTests;

public sealed class EmbeddedEmbeddingProviderTests
{
    public static bool ModelCached => Environment.GetEnvironmentVariable("LVS_TEST_EMBEDDED_MODEL_CACHE") is { Length: > 0 };

    [Fact]
    public void Embedded_configuration_uses_pinned_profile_and_ignores_external_settings()
    {
        using var root = new TemporaryDirectory();
        var config = LocalVectorSearchConfigLoader.Load(
            ["--embedding-provider", "embedded", "--embedding-endpoint", "not-an-endpoint", "--embedding-model", "bge-m3:latest"],
            root.Path, "");
        Assert.True(config.Embedding.Enabled);
        Assert.Equal(EmbeddedEmbeddingProvider.Profile.ModelIdentity, config.Embedding.EffectiveModel);
        Assert.Equal(384, config.Embedding.EffectiveDimensions);
    }

    [Fact]
    public async Task Constructor_and_empty_batch_do_not_download_or_create_cache()
    {
        using var root = new TemporaryDirectory();
        var cache = Path.Combine(root.Path, "not-created");
        using var provider = new EmbeddedEmbeddingProvider(cache);
        Assert.Empty(await provider.EmbedBatchAsync([], TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(cache));
    }

    [Fact]
    public void Embedded_download_and_directory_are_configurable()
    {
        using var root = new TemporaryDirectory();
        var config = LocalVectorSearchConfigLoader.Load(
            ["--embedding-provider", "embedded", "--no-model-download", "--model-directory", "models"],
            root.Path, "");
        Assert.False(config.Embedding.AllowModelDownload);
        Assert.Equal(Path.Combine(root.Path, "models"), config.Embedding.ModelDirectory);
    }

    [Fact]
    public async Task Disabled_download_never_calls_downloader_or_creates_cache()
    {
        using var root = new TemporaryDirectory();
        var cache = Path.Combine(root.Path, "offline");
        var downloader = new InvalidDownloader();
        using var provider = new EmbeddedEmbeddingProvider(cache, allowDownload: false, downloader: downloader);
        var exception = await Assert.ThrowsAsync<EmbeddingProviderException>(() =>
            provider.PrepareAsync(TestContext.Current.CancellationToken));
        Assert.Contains("downloading is disabled", exception.Message);
        Assert.Equal(0, downloader.Calls);
        Assert.False(Directory.Exists(cache));
    }

    [Fact]
    public async Task Custom_downloader_is_used_but_unverified_bytes_are_never_installed()
    {
        using var root = new TemporaryDirectory();
        var cache = Path.Combine(root.Path, "invalid");
        var downloader = new InvalidDownloader();
        using var provider = new EmbeddedEmbeddingProvider(cache, downloader: downloader);
        await Assert.ThrowsAsync<EmbeddingProviderException>(() =>
            provider.PrepareAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, downloader.Calls);
        Assert.False(File.Exists(Path.Combine(cache, "model_quantized.onnx")));
        Assert.Empty(Directory.GetFiles(cache, "*.partial"));
    }

    [Fact(Skip = "Requires the explicitly prepared E5 cache.", SkipUnless = nameof(ModelCached))]
    public async Task Cached_model_normalizes_vectors_distinguishes_queries_and_searches_multilingually()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        using var provider = new EmbeddedEmbeddingProvider(
            Environment.GetEnvironmentVariable("LVS_TEST_EMBEDDED_MODEL_CACHE"), new RejectDownload(), allowDownload: false);
        await provider.PrepareAsync(cancellationToken);
        var documents = await provider.EmbedBatchAsync(["Как настроить резервное копирование", "A cat sleeps"], cancellationToken);
        var query = await provider.EmbedQueryAsync("Как настроить резервное копирование", cancellationToken);
        Assert.Equal(2, documents.Count);
        foreach (var vector in documents.Append(query))
        {
            Assert.Equal(384, vector.Values.Length);
            Assert.InRange(vector.Values.Sum(x => x * x), 0.999f, 1.001f);
        }
        Assert.NotEqual(documents[0].Values, query.Values);

        await File.WriteAllTextAsync(Path.Combine(root.Path, "backup.md"), "# Backup\nSchedule automatic backups of your database to external storage.", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root.Path, "cat.md"), "# Cats\nThe cat sleeps beside a sunny window.", cancellationToken);
        await using var kb = KnowledgeBase.Open(
            new KnowledgeBaseOptions(root.Path, Path.Combine(root.Path, "index.db")) { Embedding = EmbeddedEmbeddingProvider.Profile },
            provider);
        var indexing = await kb.ReindexAsync(new ReindexRequest(ReindexScope.Changed, false), cancellationToken);
        Assert.Equal(2, indexing.IndexedFiles);
        Assert.Null(indexing.Warning);
        var results = await kb.SearchAsync(new SearchRequest("Как настроить резервное копирование базы данных?", SearchMode.Semantic, 2), cancellationToken);
        Assert.Null(results.Warning);
        Assert.Equal("backup.md", results.Results[0].Path);
    }

    private sealed class InvalidDownloader : IEmbeddedModelDownloader
    {
        public int Calls { get; private set; }

        public async Task DownloadAsync(EmbeddedModelFile file, Stream destination,
            IProgress<EmbeddedModelDownloadProgress>? progress, CancellationToken cancellationToken)
        {
            Calls++;
            await destination.WriteAsync(new byte[] { 1, 2, 3 }, cancellationToken);
        }
    }

    private sealed class RejectDownload : IProgress<EmbeddedModelDownloadProgress>
    {
        public void Report(EmbeddedModelDownloadProgress value)
            => throw new InvalidOperationException("A verified, prepared cache must not download files.");
    }
}

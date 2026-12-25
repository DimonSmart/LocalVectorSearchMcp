using DimonSmart.LocalVectorSearch;
using DimonSmart.LocalVectorSearch.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Configuration;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Storage;
using DimonSmart.LocalVectorSearchMcp.IntegrationTests.Helpers;
using Microsoft.Data.Sqlite;

namespace DimonSmart.LocalVectorSearchMcp.IntegrationTests;

public sealed class EmbeddedEmbeddingProviderTests
{
    public static bool ModelCached => Environment.GetEnvironmentVariable("LVS_TEST_EMBEDDED_MODEL_CACHE") is { Length: > 0 };
    public static bool BgeCached => Environment.GetEnvironmentVariable("LVS_TEST_BGE_MODEL_CACHE") is { Length: > 0 };

    [Fact]
    public void Embedded_configuration_uses_pinned_profile_and_ignores_external_settings()
    {
        using var root = new TemporaryDirectory();
        var config = LocalVectorSearchConfigLoader.Load(
            ["--embedding-provider", "embedded", "--embedding-endpoint", "not-an-endpoint"],
            root.Path, "");
        Assert.True(config.Embedding.Enabled);
        Assert.Equal(EmbeddedEmbeddingProvider.Profile.ModelIdentity, config.Embedding.EffectiveModel);
        Assert.Equal(384, config.Embedding.EffectiveDimensions);
        Assert.Equal(EmbeddedModels.DefaultName, config.Embedding.Model);
    }

    [Fact]
    public void Embedded_model_selection_controls_identity_dimensions_and_catalog()
    {
        using var root = new TemporaryDirectory();
        var config = LocalVectorSearchConfigLoader.Load(
            ["--embedding-provider", "embedded", "--embedding-model", "bge-m3"],
            root.Path, "");
        var profile = EmbeddedEmbeddingProvider.ProfileFor("bge-m3");
        Assert.Equal("bge-m3", config.Embedding.Model);
        Assert.Equal(1024, config.Embedding.EffectiveDimensions);
        Assert.Equal(profile.ModelIdentity, config.Embedding.EffectiveModel);
        Assert.NotEqual(EmbeddedEmbeddingProvider.Profile.ModelIdentity, profile.ModelIdentity);
        Assert.Equal(2, EmbeddedEmbeddingProvider.AvailableModels.Count);

        using var provider = EmbeddedEmbeddingProvider.Create("bge-m3", root.Path, allowDownload: false);
        Assert.Equal(profile, provider.ModelProfile);
        Assert.Throws<ConfigurationException>(() => KnowledgeBase.Open(
            new KnowledgeBaseOptions(root.Path, Path.Combine(root.Path, "index.db")) { Embedding = EmbeddedEmbeddingProvider.Profile },
            provider));
    }

    [Fact]
    public void Embedded_model_is_validated_and_yaml_selection_can_be_overridden()
    {
        using var root = new TemporaryDirectory();
        var yaml = Path.Combine(root.Path, "settings.yml");
        File.WriteAllText(yaml, "embedding:\n  provider: embedded\n  model: bge-m3\n");
        var fromYaml = LocalVectorSearchConfigLoader.Load(["--config", yaml], root.Path, "");
        Assert.Equal(1024, fromYaml.Embedding.EffectiveDimensions);
        var fromCli = LocalVectorSearchConfigLoader.Load(["--config", yaml, "--embedding-model", "multilingual-e5-small"], root.Path, "");
        Assert.Equal(384, fromCli.Embedding.EffectiveDimensions);
        var error = Assert.Throws<ConfigurationException>(() => LocalVectorSearchConfigLoader.Load(
            ["--embedding-provider", "embedded", "--embedding-model", "unknown-model"], root.Path, ""));
        Assert.Contains("bge-m3", error.Message);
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
        await AssertStoredVectorsAsync(Path.Combine(root.Path, "index.db"), indexing.ChunksIndexed, 384, cancellationToken);
        var results = await kb.SearchAsync(new SearchRequest("Как настроить резервное копирование базы данных?", SearchMode.Semantic, 2), cancellationToken);
        Assert.Null(results.Warning);
        Assert.Equal("backup.md", results.Results[0].Path);
        Assert.All(results.Results, result => Assert.Equal(SearchMode.Semantic, result.SearchMode));
    }

    [Fact(Skip = "Requires the explicitly prepared BGE-M3 cache.", SkipUnless = nameof(BgeCached))]
    public async Task Cached_bge_model_indexes_and_searches_multilingually()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        using var provider = EmbeddedEmbeddingProvider.Create("bge-m3",
            Environment.GetEnvironmentVariable("LVS_TEST_BGE_MODEL_CACHE"), new RejectDownload(), allowDownload: false);
        await provider.PrepareAsync(cancellationToken);
        var documents = await provider.EmbedBatchAsync(["Database backup", "A cat sleeps"], cancellationToken);
        Assert.Equal(2, documents.Count);
        foreach (var vector in documents)
        {
            Assert.Equal(1024, vector.Values.Length);
            Assert.InRange(vector.Values.Sum(x => x * x), 0.999f, 1.001f);
        }
        await File.WriteAllTextAsync(Path.Combine(root.Path, "backup.md"), "# Backup\nSchedule automatic backups of your database to external storage.", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root.Path, "cat.md"), "# Cats\nThe cat sleeps beside a sunny window.", cancellationToken);
        var indexPath = Path.Combine(root.Path, "index.db");
        await using (var kb = KnowledgeBase.Open(new KnowledgeBaseOptions(root.Path, indexPath) { Embedding = provider.ModelProfile }, provider))
        {
            var indexing = await kb.ReindexAsync(new ReindexRequest(ReindexScope.Changed, false), cancellationToken);
            Assert.Equal(2, indexing.IndexedFiles);
            Assert.Null(indexing.Warning);
            await AssertStoredVectorsAsync(indexPath, indexing.ChunksIndexed, 1024, cancellationToken);
            var results = await kb.SearchAsync(new SearchRequest("Как настроить резервное копирование базы данных?", SearchMode.Semantic, 2), cancellationToken);
            Assert.Null(results.Warning);
            Assert.Equal("backup.md", results.Results[0].Path);
            Assert.All(results.Results, result => Assert.Equal(SearchMode.Semantic, result.SearchMode));
        }
        // A provider with a different model cannot open this vector space as compatible.
        using var e5 = new EmbeddedEmbeddingProvider(allowDownload: false);
        await using var changed = KnowledgeBase.Open(new KnowledgeBaseOptions(root.Path, indexPath) { Embedding = e5.ModelProfile }, e5);
        await Assert.ThrowsAsync<IndexCompatibilityException>(() =>
            changed.SearchAsync(new SearchRequest("backup", SearchMode.Semantic, 2), cancellationToken));
    }

    private static async Task AssertStoredVectorsAsync(string indexPath, int expectedChunks, int dimensions, CancellationToken token)
    {
        Assert.True(expectedChunks >= 2);
        await using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = indexPath }.ToString());
        await db.OpenAsync(token);
        SqliteVectorExtensionLoader.Load(db);
        await using var command = db.CreateCommand();
        command.CommandText = "select embedding from chunk_vectors";
        await using var reader = await command.ExecuteReaderAsync(token);
        var vectors = new HashSet<string>();
        var rows = 0;
        while (await reader.ReadAsync(token))
        {
            var bytes = (byte[])reader.GetValue(0);
            Assert.Equal(dimensions * sizeof(float), bytes.Length);
            var values = new float[dimensions];
            Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
            Assert.All(values, value => Assert.True(float.IsFinite(value)));
            Assert.InRange(values.Sum(value => value * value), 0.999f, 1.001f);
            vectors.Add(Convert.ToBase64String(bytes));
            rows++;
        }
        Assert.Equal(expectedChunks, rows);
        Assert.True(vectors.Count >= 2, "Different documents must not share a constant placeholder vector.");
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

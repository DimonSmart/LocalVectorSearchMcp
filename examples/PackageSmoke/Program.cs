using DimonSmart.LocalVectorSearch;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;

var directory = Directory.CreateTempSubdirectory("vector-package-smoke-");
try
{
    using (var sqlite = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
    {
        sqlite.Open();
        using var versionCommand = sqlite.CreateCommand();
        versionCommand.CommandText = "select sqlite_version()";
        var sqliteVersion = Version.Parse((string)versionCommand.ExecuteScalar()!);
        Check(sqliteVersion >= new Version(3, 50, 2), $"patched SQLite runtime ({sqliteVersion})");
    }
    var a = Directory.CreateDirectory(Path.Combine(directory.FullName, "a")).FullName;
    var b = Directory.CreateDirectory(Path.Combine(directory.FullName, "b")).FullName;
    var longText = string.Join(" ", Enumerable.Repeat("copper", 50)) + " finalmarker.";
    await File.WriteAllTextAsync(Path.Combine(a, "notes.md"), "# Metal\n\n" + longText);
    await File.WriteAllTextAsync(Path.Combine(b, "notes.md"), "# Fruit\n\nBanana orchard.");
    var aOptions = new KnowledgeBaseOptions(a, Path.Combine(directory.FullName, "a.db"));
    var bOptions = new KnowledgeBaseOptions(b, Path.Combine(directory.FullName, "b.db"))
    {
        Embedding = new EmbeddingProfile("smoke:fruit-v1", 2)
    };
    var provider = new TestEmbeddingProvider();
    await using (var first = KnowledgeBase.Open(aOptions))
    await using (var second = KnowledgeBase.Open(bOptions, provider))
    {
        await Task.WhenAll(first.ReindexAsync(new(ReindexScope.Changed, false)), second.ReindexAsync(new(ReindexScope.Changed, false)));
        var copper = await first.RetrieveAsync(new("copper", SearchMode.Lexical, 5));
        Check(copper.Results.Any(x => x.Content.Contains("finalmarker.", StringComparison.Ordinal)), "full indexed chunk");
        Check((await first.SearchAsync(new("banana", SearchMode.Lexical, 5))).Results.Count == 0, "lexical isolation");
        Check((await second.SearchAsync(new("copper", SearchMode.Lexical, 5))).Results.Count == 0, "vector database isolation");
        Check((await second.SearchAsync(new("banana", SearchMode.Semantic, 5))).Results.Count == 1, "custom semantic provider");
        Check((await second.SearchAsync(new("banana", SearchMode.Hybrid, 5))).Results.Count == 1, "hybrid retrieval");
        Check((await first.GetStatusAsync()).IndexMode == "lexical", "embedding-free status");
        Check((await first.ReadAsync("notes.md")).Elements.Count > 0, "source read");
        provider.Fail = true;
        var fallback = await second.SearchAsync(new("banana", SearchMode.Hybrid, 5));
        Check(fallback.Results.Single().SearchMode == SearchMode.Lexical && fallback.Warning is not null, "hybrid fallback");
        await File.WriteAllTextAsync(Path.Combine(a, "notes.md"), "# Metal\n\nZinc.");
        await first.ReconcileAsync("notes.md");
        Check((await first.SearchAsync(new("copper", SearchMode.Lexical, 5))).Results.Count == 0, "incremental removal");
        Check((await first.SearchAsync(new("zinc", SearchMode.Lexical, 5))).Results.Count == 1, "incremental replacement");
    }

    await using var reopened = KnowledgeBase.Open(aOptions);
    Check((await reopened.SearchAsync(new("zinc", SearchMode.Lexical, 5))).Results.Count == 1, "reopen persisted index");
    Console.WriteLine("Package smoke passed.");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    directory.Delete(recursive: true);
}

static void Check(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException($"Failed: {name}");
    Console.WriteLine($"PASS {name}");
}

sealed class TestEmbeddingProvider : IEmbeddingProvider
{
    public bool Fail { get; set; }
    public Task<IReadOnlyList<EmbeddingVector>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Fail) throw new EmbeddingProviderException("Simulated unavailable provider.");
        return Task.FromResult<IReadOnlyList<EmbeddingVector>>(texts.Select(t => new EmbeddingVector(t.Contains("banana", StringComparison.OrdinalIgnoreCase) ? [1f, 0f] : [0f, 1f])).ToList());
    }
}

# Embedded Markdown search

Reference the library package in a .NET 10 application:

```sh
dotnet add package DimonSmart.LocalVectorSearch
```

The package contains the search engine and its Core contracts assembly. It does not depend on the MCP tool, its CLI, image/PDF services or YAML loader.

```csharp
using DimonSmart.LocalVectorSearch;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Search;

await using var kb = KnowledgeBase.Open(new KnowledgeBaseOptions(
    "/absolute/markdown/root", "/absolute/index.db"));
await kb.ReindexAsync(new ReindexRequest(ReindexScope.Changed, false));
var hits = await kb.SearchAsync(new SearchRequest("search terms", SearchMode.Lexical, 10));
foreach (var hit in hits.Results)
    Console.WriteLine(hit.Snippet);
```

No Ollama or other embedding service is necessary for lexical search.
Use a different absolute database path for every independent Markdown root.
Open one handle per database, await all operations before disposing it, and
call reindex when files change, or `ReconcileAsync(relativePath)` to update or remove a single indexed file. No background watcher or CLI is started.
The application's original documents remain its responsibility.

For semantic/hybrid ranking, specify an `EmbeddingProfile` with a stable
model identity, exact dimensions, and optionally batch size; pass an
`IEmbeddingProvider` to `KnowledgeBase.Open`. Its batches must return one
vector per input, in input order. Signal an unavailable model with `EmbeddingProviderException` to enable hybrid fallback. Changing the embedding identity or
dimensions requires a forced reindex. Use a distinct identity for different
vector spaces, even if the dimension is equal. The host owns the lifetime
of a supplied provider. Select `SearchMode.Semantic` or `SearchMode.Hybrid`
explicitly (or configure `KnowledgeBaseOptions.Search`). Hybrid search
falls back to lexical on a provider failure during retrieval. To index
without embeddings, omit the profile and provider.

`GetStatusAsync` reports index state and compatibility; `ReadAsync` reads
a bounded slice of the current source, which can differ from indexed content.
Scores are rank-based and must not be interpreted as cosine similarity.

For RAG context, call `RetrieveAsync` with the same request instead of
`SearchAsync`. Each result includes the complete indexed chunk in
`Content` plus its search metadata in `Match`; the MCP tool continues
returning the existing compact snippets and read hints.

## Publishing

The existing version-tag release workflow publishes the search library and the MCP .NET tool at the same version. The Core assembly is included in the search package, not released separately.
Run `publish-next-version.bat` from a clean checkout to create the next
release tag. The release verifies a standalone consumer before uploading
and checks that both versions appear on nuget.org.

The existing NuGet Trusted Publishing policy for the `DimonSmart` account
must authorize repository `DimonSmart/LocalVectorSearchMcp`, workflow
`release.yml`. If the policy restricts package IDs or publishing scopes,
include `DimonSmart.LocalVectorSearch` and authorize creating new packages
as well as publishing new versions. The existing MCP package must remain
authorized. See [NuGet Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing).
No persistent API key is needed.

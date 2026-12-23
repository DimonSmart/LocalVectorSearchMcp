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

## Local embeddings without Ollama

For local CPU vectorization, select the built-in multilingual E5-small (default) or BGE-M3 provider (v0.1.8+).
It uses ONNX Runtime and SentencePiece, with no Python, GPU, or Ollama.
Pinned quantized models are stored outside the NuGet package (E5 ~123 MB; BGE-M3 ~575 MB including tokenizers). The first explicit preparation or embedding operation
downloads missing files from Hugging Face with size and SHA-256 verification.
Later requests work offline; there is no download for lexical-only use.

```csharp
using DimonSmart.LocalVectorSearch.Embeddings;

using var provider = EmbeddedEmbeddingProvider.Create("bge-m3"); // or "multilingual-e5-small"
await provider.PrepareAsync(); // Optional pre-download; can report progress to the host.
await using var kb = KnowledgeBase.Open(
    new KnowledgeBaseOptions(root, indexPath) { Embedding = provider.ModelProfile },
    provider);
await kb.ReindexAsync(new ReindexRequest(ReindexScope.Changed, false));
var hits = await kb.SearchAsync(new SearchRequest("search question", SearchMode.Hybrid, 10));
```

The optional constructor arguments are a model/cache directory,
`IProgress<EmbeddedModelDownloadProgress>`, `allowDownload` (default true),
and an `IEmbeddedModelDownloader` implementation. A custom downloader can
provide the pinned assets from another source or require user confirmation;
the library always verifies the bytes before installing them. By default all projects share
the current user's local application data directory under
`DimonSmart/LocalVectorSearch/models/<revision>`. The cache may also be
pre-populated for offline installation with the model-specific ONNX file and `sentencepiece.bpe.model` from the exact pinned revision (see [configuration](configuration.md#embedded-semantic-search-without-ollama)). For example: `EmbeddedEmbeddingProvider.Create("bge-m3", "/models/bge", allowDownload: false)`.
This never calls the downloader, never writes to the model directory, and
fails with an actionable provider error if either asset is absent or invalid. Enumerate `EmbeddedEmbeddingProvider.AvailableModels` for names and dimensions; this never downloads anything. Use `provider.ModelProfile` for each selected model, or `ProfileFor(modelName)` without loading weights. The original constructor and static `Profile` still select default E5. E5 distinguishes query and document prefixes through `EmbedQueryAsync` and `EmbedBatchAsync`; BGE-M3 uses its dense sentence embedding without prefixes. Existing custom providers retain their behavior via the
default query method. The selected model accepts at most 512 tokens, including prefixes;
for long content, smaller chunks (for example 1600 bytes) can reduce truncation.
Changing embedding profile requires an explicit forced rebuild.
The original [E5-small model](https://huggingface.co/intfloat/multilingual-e5-small)
and [BGE-M3 model](https://huggingface.co/BAAI/bge-m3) are MIT licensed; pinned CPU quantized exports are available from [Xenova E5](https://huggingface.co/Xenova/multilingual-e5-small/tree/761b726dd34fb83930e26aab4e9ac3899aa1fa78) and [Xenova BGE-M3](https://huggingface.co/Xenova/bge-m3/tree/4de13258303883538bd53b696b452bf8099f0858).

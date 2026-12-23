# Getting started

This guide installs LocalVectorSearchMcp, connects it to Claude Code or Codex, builds the first index, and verifies that search works.

## Prerequisites

- .NET 10 SDK for installation, .NET 10 runtime to execute an already installed tool, or a self-contained binary.
- Optional: [Ollama](https://ollama.com/) or another OpenAI-compatible embedding endpoint. For v0.1.7+, the built-in CPU E5 model is an alternative; lexical-only needs neither.
- Claude Code, Codex, or both.
- A project containing Markdown documentation.

The default configuration uses:

```text
Embedding endpoint: http://localhost:11434/v1
Embedding model:    bge-m3:latest
Indexed files:      **/*.md
Index path:         .local-vector-search-mcp/index.db
Search mode:        hybrid
```

## 1. Install LocalVectorSearchMcp

```bash
dotnet tool install --global DimonSmart.LocalVectorSearchMcp
```

Confirm that the command is available:

```bash
local-vector-search-mcp --status
```

Running `--status` outside the intended project is harmless, but the reported index state will be based on that current directory.

## 2. Choose your search engine

For semantic and hybrid search without Ollama (v0.1.7+):

```bash
local-vector-search-mcp --embedding-provider embedded --reindex
```

The first embedding operation downloads a pinned multilingual E5-small
model (about 123 MB total). Afterwards it works offline. See
[embedded model configuration](configuration.md#embedded-semantic-search-without-ollama)
for pre-downloading, a shared cache, or disabling downloads entirely.


Alternatively, for an entirely local FTS5-only index (no Ollama or HTTP calls):

```bash
local-vector-search-mcp --embedding-provider none --search-mode lexical --reindex
```

Choose one provider for a fresh index, and use the same arguments in step 3. Changing providers requires a compatible existing index or an explicit forced rebuild.

To use Ollama (the default provider) instead:

```bash
ollama pull bge-m3:latest
ollama serve
```

Skip `ollama serve` when Ollama is already running as a service or desktop application.

For the OpenAI-compatible option, the endpoint must be reachable during vector indexing or semantic search. It is not needed for embedded E5 or lexical-only mode.

## 3. Connect an MCP client

Run the registration command from the project root. The examples below use embedded E5. For lexical-only, replace `--embedding-provider embedded` with `--embedding-provider none --search-mode lexical`. For Ollama, omit the provider switch.

### Claude Code

```bash
claude mcp add local-vector-search \
  --scope local \
  --transport stdio \
  -- local-vector-search-mcp --project-root "$PWD" --embedding-provider embedded
```

### Codex

```bash
codex mcp add local-vector-search \
  -- local-vector-search-mcp --project-root "$PWD" --embedding-provider embedded
```

Detailed client-specific setup:

- [Claude Code](clients/claude-code.md)
- [Codex](clients/codex.md)

## 4. Build the first index

The preferred workflow is to let the agent call the MCP tools:

```text
Use kb_status to inspect the local documentation index.
If it is empty or missing, run kb_reindex.
Poll kb_status until indexing.isRunning is false.
Then search for the project's main architectural decisions.
```

`kb_reindex` returns after the background operation is accepted; final counts are reported by `kb_status.indexing.last.result`.

You can also build the index synchronously from the project root:

```bash
local-vector-search-mcp --embedding-provider embedded --reindex
```

Use the same provider arguments as the registered server. The generated database is stored at:

```text
<project-root>/.local-vector-search-mcp/index.db
```

Add `.local-vector-search-mcp/` to `.gitignore`; the index is local runtime data and should not be committed.

## 5. Verify exact search (and optional semantic search)

First ask for a term that appears literally in your Markdown:

```text
Search the project documentation for "Reciprocal Rank Fusion"
and show the most relevant source.
```

Then ask the same idea without using the exact phrase:

```text
Find the documentation that explains how lexical and vector
result rankings are combined.
```

The first request validates exact retrieval. The second applies only when semantic/hybrid embeddings are enabled.

See [Verification](verification.md) for a complete smoke-test checklist.

## 6. Configure a different documentation root

For a `docs` folder, register the server with `--root docs`.

### Claude Code

```bash
claude mcp add local-vector-search \
  --scope local \
  --transport stdio \
  -- local-vector-search-mcp \
    --root docs --embedding-provider embedded
```

### Codex

```bash
codex mcp add local-vector-search \
  -- local-vector-search-mcp \
    --root docs --embedding-provider embedded
```

See [Configuration](configuration.md) for embedding, include/exclude, storage, chunking, and search options, and [IDD integration](integrations/intent-driven-development.md) for an explicit project-root, .NET local tool, and `dnx`.

## Run without a global installation

Use `dnx` from the .NET 10 SDK with a pinned published version (replace
`<version>` with the desired version from NuGet.org):

```bash
dnx DimonSmart.LocalVectorSearchMcp@<version> --yes -- \
  --project-root "$PWD" --embedding-provider none --search-mode lexical --status

codex mcp add local-vector-search -- dnx DimonSmart.LocalVectorSearchMcp@<version> --yes -- \
  --project-root "$PWD" --embedding-provider none --search-mode lexical --watch-files

claude mcp add --transport stdio local-vector-search -- dnx DimonSmart.LocalVectorSearchMcp@<version> --yes -- \
  --project-root "$PWD" --embedding-provider none --search-mode lexical --watch-files
```

The same flags work with `embedded` on v0.1.7+ (omit the lexical search
override for hybrid search). See [ChatGPT via Secure MCP Tunnel](clients/chatgpt-secure-tunnel.md)
for connecting a local server to ChatGPT.

## Next steps

- [Configure Claude Code](clients/claude-code.md)
- [Configure Codex](clients/codex.md)
- [Customize indexing and embeddings](configuration.md)
- [Update or rebuild the tool and index](maintenance.md)
- [Diagnose startup and search problems](troubleshooting.md)

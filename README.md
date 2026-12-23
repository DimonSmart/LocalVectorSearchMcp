# Local Vector Search MCP

<!-- mcp-name: io.github.DimonSmart/local-vector-search-mcp -->

**Give AI agents searchable, editable access to your project's Markdown without loading the entire knowledge base into their context.**

[![MCP tool on NuGet](https://img.shields.io/nuget/v/DimonSmart.LocalVectorSearchMcp?label=MCP%20tool)](https://www.nuget.org/packages/DimonSmart.LocalVectorSearchMcp)
[![.NET library on NuGet](https://img.shields.io/nuget/v/DimonSmart.LocalVectorSearch?label=.NET%20library)](https://www.nuget.org/packages/DimonSmart.LocalVectorSearch)
[![Local Vector Search MCP server](https://mcprush.com/badge/local-vector-search-mcp/card.svg)](https://mcprush.com/to/local-vector-search-mcp?ref=badge)

LocalVectorSearchMcp turns a folder of Markdown into a local knowledge base
for **Codex, Claude Code, ChatGPT, and your own .NET applications**. Find the
right passage, read it directly from the source, and update it safely.
Your Markdown files remain the source of truth.

![Local Vector Search workflow: Markdown files feed a local search and editing engine; the AI client receives focused context and can apply guarded changes.](https://raw.githubusercontent.com/DimonSmart/LocalVectorSearchMcp/main/docs/images/local-vector-search.svg)

## What can you do with it?

- **Find what you mean, not just what you type.** Combine exact keyword search with multilingual semantic search.
- **Give coding agents the right context.** Retrieve relevant sections of specifications, ADRs and guides instead of loading every document.
- **Maintain living documentation.** Let agents edit a particular paragraph, list item, table cell or entire section with optimistic concurrency protection.
- **Navigate a knowledge base.** Find incoming and outgoing Markdown links, inspect outlines, and detect broken references.
- **Build a writing workbench.** Manage illustrations, read image previews, download workspace files and export Markdown to PDF books.

## Quick start

Install the MCP server as a .NET tool (requires .NET 10):

```bash
dotnet tool install --global DimonSmart.LocalVectorSearchMcp
```

From your project's directory, build a semantic and keyword index using E5 (v0.1.7+, no Ollama or GPU required):

```bash
local-vector-search-mcp --embedding-provider embedded --reindex
```

Connect your agent using the same provider. For example, with Codex:

```bash
codex mcp add local-vector-search -- local-vector-search-mcp \
  --project-root "$PWD" --embedding-provider embedded --watch-files
```

Prefer keyword search without any model? Replace `--embedding-provider embedded` in both commands with `--embedding-provider none --search-mode lexical`. For an existing index, switching the provider requires an explicit forced rebuild.

Then ask:

> Before implementing this feature, find the relevant project requirements and architectural decisions. Read the matching sections and explain what constraints apply.

See the [complete setup guide](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/getting-started.md),
[Claude Code setup](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/clients/claude-code.md),
[Codex setup](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/clients/codex.md), and
[ChatGPT via Secure MCP Tunnel](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/clients/chatgpt-secure-tunnel.md).
You can also run a pinned release directly with `dnx`, without a global installation.

## Your choice of search engine

| Provider | Best for | Requirements |
| --- | --- | --- |
| `embedded` | Multilingual semantic and hybrid search | CPU: E5-small (~123 MB, default) or BGE-M3 (~575 MB, v0.1.8+); one-time download or pre-provisioned files |
| `openai-compatible` | Your preferred embedding model, including BGE-M3 | Ollama or another OpenAI-compatible endpoint (existing default) |
| `none` | Exact terms, identifiers, and fully offline operation | No embedding model or service |

Embedded models work offline after model preparation. Select BGE-M3 with `--embedding-model bge-m3`. You can disable downloading
entirely, provide the model yourself, or implement a custom downloader in .NET.
See [embedding configuration](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/configuration.md#embedded-semantic-search-without-ollama).

No cloud database. One SQLite index per project. Read-only source access by
default; source edits and file watching are explicit opt-ins. Remote embedding
endpoints are disabled unless you explicitly permit them. The MCP server returns focused results rather than the entire index.

## Use it as a .NET library

Want Markdown retrieval or RAG inside your own application without starting
an MCP server?

```bash
dotnet add package DimonSmart.LocalVectorSearch
```

Use the same indexing and search engine with lexical search, a supplied embedding
provider, or built-in local E5. See the [library API and examples](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/library.md).

## Documentation

| I want to… | Read |
| --- | --- |
| Install, connect, and index my first project | [Getting started](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/getting-started.md) |
| Choose a model, restrict file scope, enable edits | [Configuration](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/configuration.md) |
| Use the MCP tools for search, editing, links, images and PDF | [MCP tool reference](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/mcp-tools.md) |
| Index project intents in Intent-Driven Development | [IDD integration](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/integrations/intent-driven-development.md) |
| Embed search in my own .NET application | [.NET library](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/library.md) |
| Update, rebuild, or diagnose an index | [Maintenance](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/maintenance.md) · [Troubleshooting](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/troubleshooting.md) · [Verification](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/docs/verification.md) |

[Official MCP Registry](https://registry.modelcontextprotocol.io/v0.1/servers?search=io.github.DimonSmart%2Flocal-vector-search-mcp) ·
[Product intent](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/.idd/intent/0001.spec-product-overview.md) ·
[Architecture](https://github.com/DimonSmart/LocalVectorSearchMcp/blob/main/.idd/intent/0006.adr-mcp-sqlite-hybrid-architecture.md)

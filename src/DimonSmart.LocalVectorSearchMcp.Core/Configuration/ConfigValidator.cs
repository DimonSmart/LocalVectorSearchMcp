using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;

namespace DimonSmart.LocalVectorSearchMcp.Core.Configuration;

public static class ConfigValidator
{
    public static void Validate(LocalVectorSearchMcpConfig config, bool allowCustomEmbeddingProvider = false)
    {
        if (string.IsNullOrWhiteSpace(config.Storage.Path)) throw new ConfigurationException("storage.path is required.");
        if (string.IsNullOrWhiteSpace(config.KnowledgeBase.Root)) throw new ConfigurationException("knowledgeBase.root is required.");
        if (!Path.IsPathFullyQualified(config.KnowledgeBase.Root)) throw new ConfigurationException("knowledgeBase.root must be absolute after path resolution.");
        if (!Directory.Exists(config.KnowledgeBase.Root)) throw new ConfigurationException("knowledgeBase.root does not exist.");
        if (config.KnowledgeBase.Include.Count == 0) throw new ConfigurationException("knowledgeBase.include must contain at least one pattern.");
        if (config.KnowledgeBase.Include.Concat(config.KnowledgeBase.Exclude).Any(string.IsNullOrWhiteSpace)) throw new ConfigurationException("knowledgeBase include and exclude patterns must not be blank.");
        if (config.Embedding.Provider is not ("openai-compatible" or "none" or "embedded") && !(allowCustomEmbeddingProvider && config.Embedding.Provider == "custom")) throw new ConfigurationException("embedding.provider must be openai-compatible, embedded or none.");
        if (config.Embedding.Provider == "openai-compatible" && string.IsNullOrWhiteSpace(config.Embedding.ApiKey)) throw new ConfigurationException("embedding.apiKey is required.");
        if (config.Embedding.Enabled && string.IsNullOrWhiteSpace(config.Embedding.EffectiveModel)) throw new ConfigurationException("embedding.model is required.");
        if (config.Embedding.Enabled && config.Embedding.Provider != "embedded" && config.Embedding.Dimensions is <= 0) throw new ConfigurationException("embedding.dimensions must be greater than 0 when specified.");
        if (config.Embedding.BatchSize < 1) throw new ConfigurationException("embedding.batchSize must be greater than 0.");
        if (config.Embedding.TimeoutSeconds < 1) throw new ConfigurationException("embedding.timeoutSeconds must be greater than 0.");
        if (config.Chunking.MaxChunkBytes < 1) throw new ConfigurationException("chunking.maxChunkBytes must be greater than 0.");
        if (config.Chunking.MaxElements < 1) throw new ConfigurationException("chunking.maxElements must be greater than 0.");
        if (config.Search.SemanticCandidatePoolSize < 1) throw new ConfigurationException("search.semanticCandidatePoolSize must be greater than 0.");
        if (config.Search.LexicalCandidatePoolSize < 1) throw new ConfigurationException("search.lexicalCandidatePoolSize must be greater than 0.");
        if (config.Search.MaxResults < 1) throw new ConfigurationException("search.maxResults must be greater than 0.");
        if (config.Search.RrfK < 1) throw new ConfigurationException("search.rrfK must be greater than 0.");
        if (config.Embedding.Provider == "openai-compatible")
        {
            if (!Uri.TryCreate(config.Embedding.Endpoint, UriKind.Absolute, out var endpoint)) throw new ConfigurationException("embedding.endpoint must be an absolute URI.");
            if (!config.Embedding.AllowRemoteEndpoint && !IsLoopbackHost(endpoint)) throw new ConfigurationException("embedding.endpoint must be loopback unless allowRemoteEndpoint is true.");
        }

    }

    private static bool IsLoopbackHost(Uri endpoint)
        => endpoint.IsLoopback || endpoint.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || endpoint.Host is "127.0.0.1" or "::1" or "[::1]";
}

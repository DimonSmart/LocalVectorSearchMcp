using DimonSmart.LocalVectorSearchMcp.Core.Configuration;
using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Search;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Yaml;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using System.Text.RegularExpressions;

namespace DimonSmart.LocalVectorSearchMcp.Infrastructure.Configuration;

public static class LocalVectorSearchConfigLoader
{
    public static LocalVectorSearchMcpConfig Load(
        string[] args,
        string? currentDirectory = null,
        string? claudeProjectDirectory = null)
    {
        var options = CommandLineConfigOptionsParser.Parse(args);
        var baseCurrentDirectory = Path.GetFullPath(currentDirectory ?? Directory.GetCurrentDirectory());
        var projectRoot = ResolveProjectRoot(baseCurrentDirectory, claudeProjectDirectory ?? Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR"), options.ProjectRoot);

        var configPath = string.IsNullOrWhiteSpace(options.ConfigPath)
            ? null
            : ResolveConfigPath(options.ConfigPath, options.ProjectRoot is null ? baseCurrentDirectory : projectRoot);
        var config = configPath is null ? new LocalVectorSearchMcpConfig() : LoadYaml(configPath);

        var yamlBaseDirectory = config.Paths.RelativeTo switch
        {
            "project" => projectRoot,
            "config" when configPath is not null => Path.GetDirectoryName(configPath)!,
            "config" => throw new ConfigurationException("paths.relativeTo: config requires --config."),
            _ => throw new ConfigurationException("paths.relativeTo must be project or config.")
        };

        config = ApplyCliOverrides(config, options);
        config = ResolvePaths(config, projectRoot, yamlBaseDirectory, options);
        ConfigValidator.Validate(config);
        return config;
    }

    private static LocalVectorSearchMcpConfig LoadYaml(string path)
    {
        if (!File.Exists(path))
        {
            throw new ConfigurationException($"Configuration file was not found: {path}");
        }

        var yaml = File.ReadAllText(path);
        if (Regex.IsMatch(yaml, @"(?m)^knowledgeBases\s*:"))
        {
            throw new ConfigurationException("knowledgeBases list is no longer supported. Use singular knowledgeBase instead.");
        }
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithTypeConverter(new WireEnumYamlConverter())
            .WithTypeConverter(new ReadOnlyStringListYamlConverter())
            .IgnoreUnmatchedProperties()
            .Build();
        LocalVectorSearchMcpConfig config;
        try
        {
            config = deserializer.Deserialize<LocalVectorSearchMcpConfig>(yaml) ?? new LocalVectorSearchMcpConfig();
        }
        catch (Exception ex)
        {
            throw new ConfigurationException($"Configuration file is invalid: {path}. {ex.Message}");
        }

        return NormalizeSections(config);
    }

    private static LocalVectorSearchMcpConfig NormalizeSections(LocalVectorSearchMcpConfig config)
        => config with
        {
            Server = config.Server ?? new(),
            Paths = config.Paths ?? new(),
            Storage = config.Storage ?? new(),
            Embedding = config.Embedding ?? new(),
            Chunking = config.Chunking ?? new(),
            Search = config.Search ?? new(),
            KnowledgeBase = config.KnowledgeBase ?? new()
        };

    private static string ResolveConfigPath(string path, string currentDirectory)
        => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(currentDirectory, path));

    private static string ResolveProjectRoot(string currentDirectory, string? claudeProjectDirectory, string? explicitRoot)
    {
        if (explicitRoot is not null)
        {
            if (!Path.IsPathFullyQualified(explicitRoot))
            {
                throw new ConfigurationException("--project-root must be an absolute directory path.");
            }

            var resolved = Path.GetFullPath(explicitRoot);
            if (!Directory.Exists(resolved))
            {
                throw new ConfigurationException($"--project-root directory does not exist: {resolved}");
            }

            return resolved;
        }

        return Path.GetFullPath(string.IsNullOrWhiteSpace(claudeProjectDirectory) ? currentDirectory : claudeProjectDirectory);
    }

    private static LocalVectorSearchMcpConfig ApplyCliOverrides(LocalVectorSearchMcpConfig config, CommandLineConfigOptions options)
        => config with
        {
            Search = config.Search with
            {
                DefaultMode = ParseSearchMode(options.SearchMode, config.Search.DefaultMode)
            },
            Storage = config.Storage with
            {
                Path = options.StoragePath ?? config.Storage.Path
            },
            Embedding = ApplyEmbeddingOverrides(config.Embedding, options),
            KnowledgeBase = config.KnowledgeBase with
            {
                Root = options.Root ?? config.KnowledgeBase.Root,
                WatchFiles = options.WatchFiles ?? config.KnowledgeBase.WatchFiles,
                Include = options.Include.Count > 0 ? options.Include : config.KnowledgeBase.Include,
                Exclude = options.Exclude.Count > 0 ? options.Exclude : config.KnowledgeBase.Exclude
            }
        };

    private static EmbeddingConfig ApplyEmbeddingOverrides(EmbeddingConfig embedding, CommandLineConfigOptions options)
    {
        var result = embedding with
        {
            Provider = options.EmbeddingProvider ?? embedding.Provider,
            Endpoint = options.EmbeddingEndpoint ?? embedding.Endpoint,
            AllowModelDownload = options.AllowModelDownload ?? embedding.AllowModelDownload,
            ModelDirectory = options.ModelDirectory ?? embedding.ModelDirectory
        };
        // Do not materialize the old provider's implicit model when the provider is overridden.
        return options.EmbeddingModel is { } model ? result with { Model = model } : result;
    }

    private static SearchMode ParseSearchMode(string? mode, SearchMode defaultMode)
        => mode is null ? defaultMode : mode switch
        {
            "lexical" => SearchMode.Lexical,
            "semantic" => SearchMode.Semantic,
            "hybrid" => SearchMode.Hybrid,
            _ => throw new ConfigurationException("--search-mode must be lexical, semantic or hybrid.")
        };

    private static LocalVectorSearchMcpConfig ResolvePaths(
        LocalVectorSearchMcpConfig config,
        string projectRoot,
        string yamlBaseDirectory,
        CommandLineConfigOptions options)
        => config with
        {
            Storage = config.Storage with
            {
                Path = ToAbsolute(DefaultStoragePath(config.Storage.Path, projectRoot),
                    options.StoragePath is null ? yamlBaseDirectory : projectRoot)
            },
            Embedding = config.Embedding with
            {
                ModelDirectory = string.IsNullOrWhiteSpace(config.Embedding.ModelDirectory) ? null :
                    ToAbsolute(config.Embedding.ModelDirectory, options.ModelDirectory is null ? yamlBaseDirectory : projectRoot)
            },
            KnowledgeBase = config.KnowledgeBase with
            {
                Root = ToAbsolute(DefaultRoot(config.KnowledgeBase.Root, projectRoot),
                    options.Root is null ? yamlBaseDirectory : projectRoot)
            }
        };

    private static string DefaultRoot(string root, string projectRoot)
        => string.IsNullOrWhiteSpace(root) ? projectRoot : root;

    private static string DefaultStoragePath(string storagePath, string projectRoot)
        => string.IsNullOrWhiteSpace(storagePath)
            ? Path.Combine(projectRoot, ".local-vector-search-mcp", "index.db")
            : storagePath;

    private static string ToAbsolute(string path, string baseDirectory)
        => string.IsNullOrWhiteSpace(path)
            ? path
            : Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(baseDirectory, path));
}

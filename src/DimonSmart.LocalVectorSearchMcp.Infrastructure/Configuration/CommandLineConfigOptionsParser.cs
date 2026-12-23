using DimonSmart.LocalVectorSearchMcp.Core.Exceptions;

namespace DimonSmart.LocalVectorSearchMcp.Infrastructure.Configuration;

internal static class CommandLineConfigOptionsParser
{
    private static readonly HashSet<string> MaintenanceOptions = new(StringComparer.Ordinal)
    {
        "--reindex",
        "--status",
        "--prepare-model",
        "--force"
    };

    public static CommandLineConfigOptions Parse(string[] args)
    {
        string? configPath = null;
        string? projectRoot = null;
        string? embeddingProvider = null;
        string? searchMode = null;
        bool? watchFiles = null;
        string? root = null;
        string? storagePath = null;
        string? embeddingEndpoint = null;
        string? embeddingModel = null;
        bool? allowModelDownload = null;
        string? modelDirectory = null;
        var include = new List<string>();
        var exclude = new List<string>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--config":
                    configPath = ReadValue(args, ref i, arg);
                    break;
                case "--project-root":
                    projectRoot = ReadValue(args, ref i, arg);
                    break;
                case "--embedding-provider":
                    embeddingProvider = ReadValue(args, ref i, arg);
                    break;
                case "--search-mode":
                    searchMode = ReadValue(args, ref i, arg);
                    break;
                case "--watch-files":
                    watchFiles = true;
                    break;
                case "--no-watch-files":
                    watchFiles = false;
                    break;
                case "--root":
                    root = ReadValue(args, ref i, arg);
                    break;
                case "--storage-path":
                    storagePath = ReadValue(args, ref i, arg);
                    break;
                case "--embedding-endpoint":
                    embeddingEndpoint = ReadValue(args, ref i, arg);
                    break;
                case "--allow-model-download":
                    allowModelDownload = true;
                    break;
                case "--no-model-download":
                    allowModelDownload = false;
                    break;
                case "--model-directory":
                    modelDirectory = ReadValue(args, ref i, arg);
                    break;
                case "--embedding-model":
                    embeddingModel = ReadValue(args, ref i, arg);
                    break;
                case "--include":
                    include.Add(ReadValue(args, ref i, arg));
                    break;
                case "--exclude":
                    exclude.Add(ReadValue(args, ref i, arg));
                    break;
                default:
                    if (MaintenanceOptions.Contains(arg))
                    {
                        break;
                    }

                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ConfigurationException($"Unknown option: {arg}");
                    }

                    throw new ConfigurationException($"Unexpected argument: {arg}");
            }
        }

        return new CommandLineConfigOptions
        {
            ConfigPath = configPath,
            ProjectRoot = projectRoot,
            EmbeddingProvider = embeddingProvider,
            SearchMode = searchMode,
            WatchFiles = watchFiles,
            Root = root,
            StoragePath = storagePath,
            EmbeddingEndpoint = embeddingEndpoint,
            EmbeddingModel = embeddingModel,
            AllowModelDownload = allowModelDownload,
            ModelDirectory = modelDirectory,
            Include = include,
            Exclude = exclude
        };
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ConfigurationException($"{option} requires a value.");
        }

        index++;
        return args[index];
    }
}

using DimonSmart.LocalVectorSearch;
using DimonSmart.LocalVectorSearch.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Configuration;
using DimonSmart.LocalVectorSearchMcp.Core.Reindexing;
using DimonSmart.LocalVectorSearchMcp.Core.Workspaces;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Indexing;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Transfers;
using DimonSmart.LocalVectorSearchMcp.Infrastructure.Workspaces;
using Microsoft.Extensions.DependencyInjection;

namespace DimonSmart.LocalVectorSearchMcp.Server;

public static class ServiceRegistration
{
    public static IServiceCollection AddLocalVectorSearchMcp(
        this IServiceCollection services,
        LocalVectorSearchMcpConfig config)
    {
        services.AddLocalVectorSearch(config, modelDownloadProgress: new Progress<EmbeddedModelDownloadProgress>(p =>
            Console.Error.WriteLine($"Downloading {p.FileName}: {p.BytesReceived * 100 / p.TotalBytes}%")));
        services.AddSingleton<ReindexCoordinator>();
        services.AddSingleton<IReindexCoordinator>(
            sp => sp.GetRequiredService<ReindexCoordinator>());
        services.AddSingleton<IReindexStateReader>(
            sp => sp.GetRequiredService<ReindexCoordinator>());
        services.AddSingleton<WorkspaceIndexSynchronizationScheduler>();
        services.AddSingleton<IWorkspaceIndexSynchronizationScheduler>(
            sp => sp.GetRequiredService<WorkspaceIndexSynchronizationScheduler>());
        services.AddSingleton<IWorkspaceMutationService, WorkspaceMutationService>();
        services.AddSingleton<IWorkspaceNavigationService, WorkspaceNavigationService>();
        services.AddSingleton<IWorkspaceFileDownloadService, WorkspaceFileDownloadService>();
        services.AddSingleton<IPdfBookService, PdfBookService>();
        services.AddTransient<IWorkspaceImageService, WorkspaceImageService>();
        services.AddTransient<IWorkspaceImageMoveService, WorkspaceImageMoveService>();
        services.AddHostedService<MarkdownWorkspaceWatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<WorkspaceIndexSynchronizationScheduler>());
        services.AddHostedService(sp => sp.GetRequiredService<ReindexCoordinator>());
        services.AddHostedService<StartupIndexReconciliationService>();

        services
            .AddHttpClient<IRemoteFileDownloader, SecureFileDownloader>(
                client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(
                SecureFileDownloader.CreatePrimaryHandler);

        return services;
    }
}

namespace DimonSmart.LocalVectorSearchMcp.Server;

internal sealed record MaintenanceCommandOptions(
    bool Reindex,
    bool Status,
    bool Force)
{
    public bool PrepareModel { get; init; }
    public bool IsMaintenanceCommand => Reindex || Status || PrepareModel;

    public static MaintenanceCommandOptions Parse(string[] args)
        => new MaintenanceCommandOptions(
            Reindex: args.Contains("--reindex", StringComparer.Ordinal),
            Status: args.Contains("--status", StringComparer.Ordinal),
            Force: args.Contains("--force", StringComparer.Ordinal))
        { PrepareModel = args.Contains("--prepare-model", StringComparer.Ordinal) };
}

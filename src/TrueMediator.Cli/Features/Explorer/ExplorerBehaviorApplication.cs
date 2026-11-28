namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerBehaviorApplication(string? ComponentId, string Type,
    ExplorerResolution Resolution, string Explanation);

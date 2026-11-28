namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerPipeline(string? Scope, string RequestType, string? ResponseType,
    bool IsStream, ExplorerResolution Resolution, string Explanation,
    IReadOnlyList<ExplorerBehaviorApplication> Behaviors);

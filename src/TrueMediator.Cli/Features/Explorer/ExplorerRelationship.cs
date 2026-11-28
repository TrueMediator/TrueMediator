namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerRelationship(string Kind, string? Scope, string? TargetId,
    string? TargetType, ExplorerResolution Resolution, string Explanation);

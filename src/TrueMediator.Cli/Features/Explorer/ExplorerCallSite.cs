using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerCallSite(string Operation, string Project, string? Caller,
    string MessageType, ExplorerResolution Resolution, string Explanation, SourceLocation? Location);

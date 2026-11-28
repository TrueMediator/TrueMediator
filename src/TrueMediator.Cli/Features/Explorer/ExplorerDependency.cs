using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerDependency(string Type, string Parameter, string Constructor,
    bool Optional, SourceLocation? Location);

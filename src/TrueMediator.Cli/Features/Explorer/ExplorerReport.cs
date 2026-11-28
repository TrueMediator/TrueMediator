using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerReport(string Target, bool Complete, int TotalComponents,
    ExplorerView View, string? Query, ExplorerSelection Selection,
    IReadOnlyList<ExplorerProject> Projects, IReadOnlyList<ExplorerComponent> Components,
    IReadOnlyList<ExplorerCallSite> Calls, IReadOnlyList<AnalysisDiagnostic> Diagnostics);

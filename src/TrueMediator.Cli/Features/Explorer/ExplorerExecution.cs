using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

internal static class ExplorerExecution
{
    internal static async Task<CliResult> ExecuteAsync(string? target, ExplorerOptions? options, ExplorerView view,
        string? query, CancellationToken token)
    {
        if ((view == ExplorerView.Search || query != null) && string.IsNullOrWhiteSpace(query))
            return new CliResult(1, "Supply a non-empty component name. Use --help for examples.");
        options ??= new ExplorerOptions();
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(target, options, view, query, token);
        bool invalidSelection = view == ExplorerView.Inspect && report.Selection is (ExplorerSelection.NotFound or ExplorerSelection.Ambiguous);
        int exit = !report.Complete ? 2 : invalidSelection ? 1 : 0;
        return new CliResult(exit, ExplorerReportFormatter.Format(report, options.Format), false);
    }
}

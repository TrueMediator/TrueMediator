using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed class PipelineHandler : IRequestHandler<Pipeline, CliResult>
{
    public async Task<CliResult> Handle(Pipeline request, CancellationToken cancellationToken)
    {
        PipelineOptions options = request.Options ?? new PipelineOptions();
        if (request.Request != null && string.IsNullOrWhiteSpace(request.Request) || options.Behavior != null && string.IsNullOrWhiteSpace(options.Behavior))
            return new CliResult(1, "Supply a non-empty request/behavior name, or omit the selector to inspect all requests.");
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(request.Target, request.Request, options, cancellationToken);
        bool invalidSelection = report.RequestSelection is PipelineSelection.NotFound or PipelineSelection.Ambiguous ||
            report.BehaviorSelection is PipelineSelection.NotFound or PipelineSelection.Ambiguous;
        int exit = !report.InputsComplete ? 2 : invalidSelection ? 1 : !report.Complete ? 2 : 0;
        return new CliResult(exit, PipelineReportFormatter.Format(report, options.Format), false);
    }
}

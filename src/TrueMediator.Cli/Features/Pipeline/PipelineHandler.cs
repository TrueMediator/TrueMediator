using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed class PipelineHandler : IRequestHandler<Pipeline, CliResult>
{
    public Task<CliResult> Handle(Pipeline request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("pipeline"));
    }
}

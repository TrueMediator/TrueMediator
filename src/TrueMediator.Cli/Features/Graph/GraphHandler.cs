using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Graph;

public sealed class GraphHandler : IRequestHandler<Graph, CliResult>
{
    public Task<CliResult> Handle(Graph request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("graph"));
    }
}

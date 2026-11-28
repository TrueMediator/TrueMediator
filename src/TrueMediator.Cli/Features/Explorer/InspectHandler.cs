using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed class InspectHandler : IRequestHandler<Inspect, CliResult>
{
    public Task<CliResult> Handle(Inspect request, CancellationToken cancellationToken)
        => ExplorerExecution.ExecuteAsync(request.Target, request.Options, ExplorerView.Inspect, request.Name, cancellationToken);
}

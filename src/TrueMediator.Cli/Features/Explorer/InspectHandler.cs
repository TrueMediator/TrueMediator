using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed class InspectHandler : IRequestHandler<Inspect, CliResult>
{
    public Task<CliResult> Handle(Inspect request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("inspect"));
    }
}

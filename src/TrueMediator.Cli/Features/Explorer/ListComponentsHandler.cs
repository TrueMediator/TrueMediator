using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed class ListComponentsHandler : IRequestHandler<ListComponents, CliResult>
{
    public Task<CliResult> Handle(ListComponents request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("list"));
    }
}

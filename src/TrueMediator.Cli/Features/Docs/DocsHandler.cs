using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Docs;

public sealed class DocsHandler : IRequestHandler<Docs, CliResult>
{
    public Task<CliResult> Handle(Docs request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("docs"));
    }
}

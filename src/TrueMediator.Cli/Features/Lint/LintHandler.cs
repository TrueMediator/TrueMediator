using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Lint;

public sealed class LintHandler : IRequestHandler<Lint, CliResult>
{
    public Task<CliResult> Handle(Lint request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("lint"));
    }
}

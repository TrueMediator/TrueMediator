using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Diagnose;

public sealed class DiagnoseHandler : IRequestHandler<Diagnose, CliResult>
{
    public Task<CliResult> Handle(Diagnose request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("diagnose"));
    }
}

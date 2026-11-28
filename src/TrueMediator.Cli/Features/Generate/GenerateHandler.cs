using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Generate;

public sealed class GenerateHandler : IRequestHandler<Generate, CliResult>
{
    public Task<CliResult> Handle(Generate request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("generate"));
    }
}

using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Monitor;

public sealed class MonitorHandler : IRequestHandler<MonitorExecutions, CliResult>
{
    public Task<CliResult> Handle(MonitorExecutions request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CliResult.NotImplemented("monitor"));
    }
}

using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed class SearchHandler : IRequestHandler<Search, CliResult>
{
    public Task<CliResult> Handle(Search request, CancellationToken cancellationToken)
        => ExplorerExecution.ExecuteAsync(request.Target, request.Options, ExplorerView.Search, request.Query, cancellationToken);
}

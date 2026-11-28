using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Graph;

internal sealed class GraphCommand : Command
{
    internal GraphCommand(ISender sender, TargetOption target)
        : base("graph", "Visualize mediator architecture. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Graph(parseResult.GetValue(target)));
    }
}

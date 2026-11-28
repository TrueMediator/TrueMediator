using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Monitor;

internal sealed class MonitorCommand : Command
{
    internal MonitorCommand(ISender sender, TargetOption target)
        : base("monitor", "Monitor live mediator executions. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new MonitorExecutions(parseResult.GetValue(target)));
    }
}

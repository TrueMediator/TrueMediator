using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class ListCommand : Command
{
    internal ListCommand(ISender sender, TargetOption target)
        : base("list", "List mediator components. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new ListComponents(parseResult.GetValue(target)));
    }
}

using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class InspectCommand : Command
{
    internal InspectCommand(ISender sender, TargetOption target)
        : base("inspect", "Inspect mediator components and their relationships. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Inspect(parseResult.GetValue(target)));
    }
}

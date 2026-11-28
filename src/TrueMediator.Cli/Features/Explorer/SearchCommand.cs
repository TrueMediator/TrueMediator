using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class SearchCommand : Command
{
    internal SearchCommand(ISender sender, TargetOption target)
        : base("search", "Search mediator components. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Search(parseResult.GetValue(target)));
    }
}

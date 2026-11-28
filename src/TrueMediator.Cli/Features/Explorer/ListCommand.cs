using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class ListCommand : Command
{
    internal ListCommand(ISender sender, TargetOption target)
        : base("list", "List TrueMediator components across a project or solution.")
    {
        var options = new ExplorerCommandOptions(this);
        MediatorCommandAction.Bind(this, sender, parseResult => new ListComponents(parseResult.GetValue(target), options.Read(parseResult)));
    }
}

using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class InspectCommand : Command
{
    internal InspectCommand(ISender sender, TargetOption target)
        : base("inspect", "Inspect mediator components, relationships, and source locations.")
    {
        var name = new Argument<string?>("name")
        {
            Description = "Full or partial component name. Inspect accepts a component ID for exact selection.",
            Arity = ArgumentArity.ZeroOrOne
        };
        Arguments.Add(name);
        var options = new ExplorerCommandOptions(this);
        MediatorCommandAction.Bind(this, sender, parseResult => new Inspect(parseResult.GetValue(target), parseResult.GetValue(name), options.Read(parseResult)));
    }
}

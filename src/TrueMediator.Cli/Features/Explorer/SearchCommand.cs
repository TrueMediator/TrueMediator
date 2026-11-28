using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class SearchCommand : Command
{
    internal SearchCommand(ISender sender, TargetOption target)
        : base("search", "Find components by full or partial name (case-insensitive).")
    {
        var name = new Argument<string>("name")
        {
            Description = "Full or partial component name. Inspect accepts a component ID for exact selection.",
            Arity = ArgumentArity.ExactlyOne
        };
        Arguments.Add(name);
        var options = new ExplorerCommandOptions(this);
        MediatorCommandAction.Bind(this, sender, parseResult => new Search(parseResult.GetValue(target), parseResult.GetValue(name)!, options.Read(parseResult)));
    }
}

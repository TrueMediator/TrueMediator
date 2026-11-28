using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Docs;

internal sealed class DocsCommand : Command
{
    internal DocsCommand(ISender sender, TargetOption target)
        : base("docs", "Generate mediator documentation. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Docs(parseResult.GetValue(target)));
    }
}

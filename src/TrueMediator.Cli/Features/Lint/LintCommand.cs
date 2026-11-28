using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Lint;

internal sealed class LintCommand : Command
{
    internal LintCommand(ISender sender, TargetOption target)
        : base("lint", "Check architectural rules. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Lint(parseResult.GetValue(target)));
    }
}

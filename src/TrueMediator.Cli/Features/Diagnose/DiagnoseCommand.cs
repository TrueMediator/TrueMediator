using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Diagnose;

internal sealed class DiagnoseCommand : Command
{
    internal DiagnoseCommand(ISender sender, TargetOption target)
        : base("diagnose", "Diagnose dependency injection and registration. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Diagnose(parseResult.GetValue(target)));
    }
}

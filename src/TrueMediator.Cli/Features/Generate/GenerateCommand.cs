using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Generate;

internal sealed class GenerateCommand : Command
{
    internal GenerateCommand(ISender sender, TargetOption target)
        : base("generate", "Scaffold mediator components. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Generate(parseResult.GetValue(target)));
    }
}

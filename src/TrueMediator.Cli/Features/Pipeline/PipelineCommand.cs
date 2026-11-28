using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed class PipelineCommand : Command
{
    internal PipelineCommand(ISender sender, TargetOption target)
        : base("pipeline", "Inspect request execution pipelines. Not implemented yet.")
    {
        MediatorCommandAction.Bind(this, sender, parseResult => new Pipeline(parseResult.GetValue(target)));
    }
}

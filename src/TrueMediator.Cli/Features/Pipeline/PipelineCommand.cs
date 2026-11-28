using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed class PipelineCommand : Command
{
    internal PipelineCommand(ISender sender, TargetOption target)
        : base("pipeline", "Inspect generated request pipelines, behavior applicability, and source-visible control flow.")
    {
        var request = new Argument<string?>("request")
        {
            Description = "Request name or component ID. Omit to inspect all discovered requests.",
            Arity = ArgumentArity.ZeroOrOne
        };
        Arguments.Add(request);
        var options = new PipelineCommandOptions(this);
        MediatorCommandAction.Bind(this, sender, parseResult => new Pipeline(parseResult.GetValue(target),
            parseResult.GetValue(request), options.Read(parseResult)));
    }
}

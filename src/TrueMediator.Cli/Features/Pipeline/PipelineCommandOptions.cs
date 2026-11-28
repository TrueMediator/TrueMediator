using System.CommandLine;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed class PipelineCommandOptions
{
    private readonly Option<string?> project = new("--project") { Description = "Filter composition roots by project name or path." };
    private readonly Option<string?> ns = new("--namespace") { Description = "Filter request/behavior namespaces and their descendants." };
    private readonly Option<string?> behavior = new("--behavior") { Description = "Inspect a behavior by full/partial name or component ID." };
    private readonly Option<string?> framework = new("--framework") { Description = "Select a declared framework, for example net10.0." };
    private readonly Option<PipelineOutputFormat> format = new("--format") { Description = "Report format: text, json, or mermaid." };

    internal PipelineCommandOptions(Command command)
    {
        command.Options.Add(project);
        command.Options.Add(ns);
        command.Options.Add(behavior);
        command.Options.Add(framework);
        command.Options.Add(format);
    }
    internal PipelineOptions Read(ParseResult result) => new(result.GetValue(project), result.GetValue(ns),
        result.GetValue(behavior), result.GetValue(format), result.GetValue(framework));
}

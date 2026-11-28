using System.CommandLine;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class ExplorerCommandOptions
{
    private readonly Option<string?> project = new("--project") { Description = "Filter by project name or path (case-insensitive substring)." };
    private readonly Option<string?> ns = new("--namespace") { Description = "Filter by namespace and its descendants." };
    private readonly Option<string?> framework = new("--framework") { Description = "Select a declared framework, for example net10.0." };
    private readonly Option<ExplorerOutputFormat> format = new("--format") { Description = "Report format: text or json." };
    private readonly Option<ExplorerComponentKind?> type = new("--type")
    {
        Description = "Component kind: request, command, query, stream-request, request-handler, stream-handler, notification, notification-handler, behavior, stream-behavior, notification-strategy.",
        Arity = ArgumentArity.ExactlyOne,
        CustomParser = result =>
        {
            string value = result.Tokens.Count == 1 ? result.Tokens[0].Value.Replace("-", "", StringComparison.Ordinal) : "";
            if (Enum.TryParse(value, true, out ExplorerComponentKind kind) && Enum.IsDefined(kind) &&
                value.Equals(kind.ToString(), StringComparison.OrdinalIgnoreCase) && !int.TryParse(value, out _)) return kind;
            result.AddError("Unknown component type. See --help for supported --type values.");
            return null;
        }
    };

    internal ExplorerCommandOptions(Command command)
    {
        command.Options.Add(project);
        command.Options.Add(ns);
        command.Options.Add(type);
        command.Options.Add(format);
        command.Options.Add(framework);
    }

    internal ExplorerOptions Read(ParseResult result) => new(result.GetValue(project), result.GetValue(ns),
        result.GetValue(type), result.GetValue(format), result.GetValue(framework));
}

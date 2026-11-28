using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public static class ExplorerReportFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Format(ExplorerReport report, ExplorerOutputFormat format)
    {
        if (format == ExplorerOutputFormat.Json) return JsonSerializer.Serialize(report, JsonOptions);
        var text = new StringBuilder();
        text.AppendLine($"TrueMediator Component Explorer — {(report.Complete ? "complete" : "incomplete")}");
        text.AppendLine($"Target: {report.Target}");
        text.AppendLine($"Projects: {report.Projects.Count}; components: {report.Components.Count} of {report.TotalComponents}");
        text.AppendLine("Static source and generated registration analysis; runtime execution is not verified.");
        if (report.Selection == ExplorerSelection.Ambiguous)
            text.AppendLine("AMBIGUOUS selection: use a full name, component ID, or --project filter. All matching candidates are shown.");
        if (report.Selection == ExplorerSelection.NotFound || report.Components.Count == 0)
            text.AppendLine("No matching components found. Broaden the name or filters and review incomplete-analysis diagnostics.");
        foreach (ExplorerComponent component in report.Components)
        {
            text.AppendLine();
            text.AppendLine($"{component.FullName} [{string.Join(", ", component.Kinds)}]");
            text.AppendLine($"  Project: {component.Project ?? "(external metadata)"}; assembly: {component.Assembly}");
            foreach (SourceLocation location in component.Locations) text.AppendLine($"  Source: {Location(location)}");
            if (report.View != ExplorerView.Inspect) continue;
            text.AppendLine($"  ID: {component.Id}");
            text.AppendLine($"  Abstract: {component.Abstract}; open generic: {component.OpenGeneric}");
            foreach (string contract in component.Contracts) text.AppendLine($"  Contract: {contract}");
            foreach (ExplorerMessage message in component.Messages)
                text.AppendLine($"  {(message.IsStream ? "Stream" : "Request")}: {message.RequestType} -> {(message.ReturnsVoid ? "void (pipeline response: TrueMediator.Contracts.Unit)" : message.ResponseType)}");
            foreach (ExplorerDependency dependency in component.Dependencies)
            {
                text.AppendLine($"  Dependency: {dependency.Type} {dependency.Parameter}{(dependency.Optional ? " (optional)" : "")} — {dependency.Constructor}");
                if (dependency.Location != null) text.AppendLine($"    {Location(dependency.Location)}");
            }
            foreach (ExplorerRelationship relation in component.Relationships)
                text.AppendLine($"  {relation.Kind}: {relation.TargetType ?? "(none resolved)"} [{relation.Resolution}]" +
                    $"{(relation.Scope == null ? "" : " in " + relation.Scope)}\n    {relation.Explanation}");
            foreach (ExplorerRegistration registration in component.Registrations)
                text.AppendLine($"  Registration: {registration.Status}{(registration.Project == null ? "" : " in " + registration.Project)}\n    {registration.Explanation}");
            foreach (ExplorerCallSite site in component.Dispatches.Concat(component.Publishes))
                text.AppendLine($"  {site.Operation}: {site.Caller ?? "(unknown caller)"} [{site.Resolution}]\n    {Location(site.Location)}\n    {site.Explanation}");
            foreach (ExplorerPipeline pipeline in component.Pipelines)
            {
                text.AppendLine($"  Pipeline: {pipeline.RequestType} [{pipeline.Resolution}] in {pipeline.Scope ?? "(no discovered composition root)"}");
                text.AppendLine($"    {pipeline.Explanation}");
                if (pipeline.Behaviors.Count == 0) text.AppendLine(pipeline.Resolution == ExplorerResolution.Resolved ? "    No applicable behaviors in this generated pipeline." : "    Applicable behaviors are unresolved.");
                foreach (ExplorerBehaviorApplication behavior in pipeline.Behaviors)
                    text.AppendLine($"    Behavior: {behavior.Type} [{behavior.Resolution}]");
            }
        }
        foreach (ExplorerCallSite site in report.Calls.Where(c => c.Resolution == ExplorerResolution.Unknown))
            text.AppendLine($"\nUnresolved {site.Operation} message: {site.MessageType}\n  {Location(site.Location)}\n  {site.Explanation}");
        foreach (AnalysisDiagnostic diagnostic in report.Diagnostics)
        {
            text.AppendLine($"\n{diagnostic.Severity.ToString().ToUpperInvariant()} {diagnostic.Id} [{diagnostic.Confidence}]: {diagnostic.Message}");
            text.AppendLine($"  Project: {diagnostic.Project}");
            if (diagnostic.Location != null) text.AppendLine($"  {Location(diagnostic.Location)}");
            text.AppendLine($"  Fix: {diagnostic.Recommendation}");
        }
        return text.ToString().TrimEnd();
    }

    private static string Location(SourceLocation? location) => location == null ? "(source location unavailable)" : $"{location.File}:{location.Line}:{location.Column}";
}

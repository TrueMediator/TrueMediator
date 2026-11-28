using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public static class PipelineReportFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Format(PipelineReport report, PipelineOutputFormat format)
    {
        if (format == PipelineOutputFormat.Json) return JsonSerializer.Serialize(report, JsonOptions);
        if (format == PipelineOutputFormat.Mermaid) return PipelineMermaidFormatter.Format(report);
        var text = new StringBuilder();
        text.AppendLine($"TrueMediator Pipeline Inspector — {(report.Complete ? "complete static topology" : "incomplete")}");
        text.AppendLine($"Target: {report.Target}");
        text.AppendLine("Runtime verified: NO. Order is source-generated, inferred from configuration, or unknown.");
        text.AppendLine($"Behavior source flow coverage: {(report.BehaviorFlowComplete ? "available" : "partial / unknown")}. Helper effects and runtime branches are not verified.");
        Selection("Request", report.RequestSelection, report.RequestCandidates);
        Selection("Behavior", report.BehaviorSelection, report.BehaviorCandidates);
        if (report.Pipelines.Count == 0) text.AppendLine("No concrete request pipelines selected. Refine a name, --namespace, or --project filter; abstract/open declarations cannot produce concrete dispatch paths.");
        foreach (PipelineInspection pipeline in report.Pipelines)
        {
            text.AppendLine();
            text.AppendLine($"{pipeline.RequestType} -> {(pipeline.ReturnsVoid ? "void (pipeline response: TrueMediator.Contracts.Unit)" : pipeline.ResponseType)}{(pipeline.IsStream ? " [stream]" : "")}");
            text.AppendLine($"  Composition root: {pipeline.Project ?? "(unresolved)"}");
            text.AppendLine($"  Scope: {pipeline.Scope ?? "(none discovered)"}");
            text.AppendLine($"  Order evidence: {pipeline.OrderEvidence}; complete: {pipeline.Complete}; runtime verified: NO");
            text.AppendLine($"  {pipeline.Explanation}");
            text.AppendLine("  Nominal request path:");
            foreach (PipelinePathStep step in pipeline.RequestPath)
                text.AppendLine($"    {step.Position:00} {(step.Kind == "handler" ? "HANDLER" : step.Kind.ToUpperInvariant())} {step.Type}{(step.Location == null ? "" : " — " + Location(step.Location))}");
            text.AppendLine("  Normal response / unwind path:");
            text.AppendLine("    " + string.Join(" -> ", pipeline.ResponsePath.Select(s => s.Type)));
            if (pipeline.IsStream) text.AppendLine("    Stream enumeration can be deferred; per-element effects are not established by wrapper order.");
            if (pipeline.Handler == null)
                text.AppendLine("  Final handler unresolved. Candidates: " + (pipeline.HandlerCandidates.Count == 0 ? "none discovered" : string.Join(", ", pipeline.HandlerCandidates.Select(h => h.Type))));
            text.AppendLine("  Behavior applicability:");
            if (pipeline.Behaviors.Count == 0) text.AppendLine("    No behavior declarations selected; this is not a runtime coverage guarantee.");
            foreach (PipelineBehaviorAssessment behavior in pipeline.Behaviors)
            {
                text.AppendLine($"    {behavior.Status.ToString().ToUpperInvariant()} {behavior.Type}{(behavior.Positions.Count == 0 ? "" : " — positions " + string.Join(", ", behavior.Positions))}");
                text.AppendLine($"      {behavior.Explanation}");
                if (behavior.PotentialDuplicate) text.AppendLine("      POTENTIAL DUPLICATE: review repeated registrations / generated occurrences.");
                foreach (string issue in behavior.ConstraintIssues) text.AppendLine($"      Constraint: {issue}");
                foreach (SourceLocation location in behavior.RegistrationLocations) text.AppendLine($"      Registration: {Location(location)}");
            }
        }
        foreach (PipelineBehaviorDetail behavior in report.Behaviors)
        {
            text.AppendLine();
            text.AppendLine($"Behavior: {behavior.Component.FullName}");
            text.AppendLine($"  ID: {behavior.Component.Id}");
            foreach (SourceLocation location in behavior.Component.Locations) text.AppendLine($"  Source: {Location(location)}");
            foreach (string contract in behavior.Contracts) text.AppendLine($"  Contract: {contract}");
            foreach (string constraint in behavior.GenericConstraints) text.AppendLine($"  Constraint: {constraint}");
            foreach (PipelineDependency dependency in behavior.Dependencies) text.AppendLine($"  Dependency: {dependency.Type} {dependency.Name}{(dependency.Optional ? " (optional)" : "")}");
            Flow(behavior.Flow, "Handle flow");
            if (behavior.StreamFlow != null) Flow(behavior.StreamFlow, "Stream Handle flow");
            if (behavior.Registrations.Count == 0) text.AppendLine("  Registration: unknown; no matching composition root discovered.");
            foreach (PipelineBehaviorRegistrationInfo registration in behavior.Registrations)
                text.AppendLine($"  Registration in {registration.Project}: configured={registration.Configured}, generated={registration.Registered}, valid={registration.Valid}. {registration.Explanation}");
        }
        foreach (AnalysisDiagnostic diagnostic in report.Diagnostics)
        {
            text.AppendLine($"\n{diagnostic.Severity.ToString().ToUpperInvariant()} {diagnostic.Id} [{diagnostic.Confidence}]: {diagnostic.Message}");
            text.AppendLine($"  Project: {diagnostic.Project}");
            if (diagnostic.Location != null) text.AppendLine($"  {Location(diagnostic.Location)}");
            text.AppendLine($"  Fix: {diagnostic.Recommendation}");
        }
        return text.ToString().TrimEnd();

        void Selection(string label, PipelineSelection selection, IReadOnlyList<PipelineCandidate> candidates)
        {
            if (selection is PipelineSelection.Ambiguous or PipelineSelection.NotFound)
            {
                text.AppendLine($"{label} selection: {selection}. Use a full name, quoted component ID, or a narrower filter.");
                foreach (PipelineCandidate candidate in candidates) text.AppendLine($"  {candidate.FullName} — {candidate.Id}");
            }
        }
        void Flow(PipelineBehaviorFlow flow, string label)
        {
            text.AppendLine($"  {label}: {flow.ContinuationUse}; conditional: {Flag(flow.Conditional)}; potential short circuit: {Flag(flow.PotentialShortCircuit)}");
            text.AppendLine($"    {flow.Explanation}");
            foreach (PipelineCondition condition in flow.Conditions)
                text.AppendLine($"    Condition ({condition.Kind}): {condition.Expression}; guards next: {condition.GuardsContinuation}; possible early exit: {condition.PotentialEarlyExit} — {Location(condition.Location)}");
            foreach (PipelineExceptionRelationship relation in flow.Exceptions)
            {
                text.AppendLine($"    Exception {relation.Kind}: {relation.ExceptionType ?? "cleanup"}{(relation.Filter == null ? "" : " when " + relation.Filter)} [{relation.Coverage}] — {Location(relation.Location)}");
                text.AppendLine($"      Source actions: {string.Join(", ", relation.Actions)}. Branches are not runtime-verified.");
                if (relation.Coverage == PipelineExceptionCoverage.UnawaitedContinuation)
                    text.AppendLine("      No await covering every continuation expression was found inside this try. Async failures may escape; later/helper/blocking consumption is not resolved.");
            }
        }
    }
    private static string Flag(bool? flag) => flag == null ? "unknown" : flag.Value ? "yes" : "no source evidence";
    private static string Location(SourceLocation? location) => location == null ? "(source unavailable)" : $"{location.File}:{location.Line}:{location.Column}";
}

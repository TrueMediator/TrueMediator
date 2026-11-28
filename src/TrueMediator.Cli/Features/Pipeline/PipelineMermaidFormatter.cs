using System.Text;

namespace TrueMediator.Cli.Features.Pipeline;

internal static class PipelineMermaidFormatter
{
    internal static string Format(PipelineReport report)
    {
        var text = new StringBuilder("flowchart TB\n");
        text.AppendLine("  notice[\"Static pipeline inspection. Runtime execution is NOT verified.\"]");
        if (!report.Complete) text.AppendLine("  incomplete[\"INCOMPLETE: some source inputs or pipelines are unresolved.\"]");
        if (!report.BehaviorFlowComplete) text.AppendLine("  partial[\"Behavior control-flow coverage is partial or unknown.\"]");
        if (report.RequestSelection is PipelineSelection.Ambiguous or PipelineSelection.NotFound || report.BehaviorSelection is PipelineSelection.Ambiguous or PipelineSelection.NotFound)
            text.AppendLine($"  selection[\"Selection: request {report.RequestSelection}; behavior {report.BehaviorSelection}. Refine the name or project.\"]");
        for (int index = 0; index < report.Pipelines.Count; index++)
        {
            PipelineInspection pipeline = report.Pipelines[index];
            string prefix = "p" + index;
            text.AppendLine($"  subgraph {prefix}[\"{Escape(pipeline.RequestType)} / {Escape(pipeline.Project ?? "unresolved scope")} / {pipeline.OrderEvidence}\"]");
            for (int step = 0; step < pipeline.RequestPath.Count; step++)
            {
                PipelinePathStep node = pipeline.RequestPath[step];
                string label = node.Kind == "request" ? "Request: " : node.Kind == "handler" ? "Handler: " : node.Kind == "unresolved-handler" ? "UNRESOLVED: " : $"{step}. ";
                PipelineBehaviorDetail? detail = node.Kind == "behavior" ? report.Behaviors.FirstOrDefault(b => b.Component.Id == node.ComponentId) : null;
                PipelineBehaviorFlow? flow = detail == null ? null : pipeline.IsStream ? detail.StreamFlow ?? detail.Flow : detail.Flow;
                string annotation = flow == null ? "" : !flow.SourceAvailable ? " (source flow unknown)" : flow.PotentialShortCircuit == true ? " (short circuit possible)"
                    : flow.Conditional == true ? " (conditional)" : flow.ContinuationUse == PipelineContinuationUse.Delegated ? " (deferred flow unknown)" : "";
                text.AppendLine($"    {prefix}_s{step}[\"{label}{Escape(node.Type + annotation)}\"]");
                if (step > 0) text.AppendLine($"    {prefix}_s{step - 1} -->|request| {prefix}_s{step}");
                if (flow != null)
                    for (int exception = 0; exception < flow.Exceptions.Count; exception++)
                    {
                        PipelineExceptionRelationship relation = flow.Exceptions[exception];
                        text.AppendLine($"    {prefix}_s{step} --- {prefix}_s{step}_e{exception}[\"Source {relation.Kind}: {Escape(relation.ExceptionType ?? "cleanup")} / {relation.Coverage}\"]");
                    }
            }
            text.AppendLine($"    {prefix}_response[\"{(pipeline.IsStream ? "Stream to caller" : "Response to caller")}: {Escape(pipeline.ReturnsVoid ? "void" : pipeline.ResponseType ?? "unknown")}\"]");
            for (int step = pipeline.RequestPath.Count - 1; step > 1; step--)
                text.AppendLine($"    {prefix}_s{step} -. response .-> {prefix}_s{step - 1}");
            if (pipeline.RequestPath.Count > 1) text.AppendLine($"    {prefix}_s1 -. response .-> {prefix}_response");
            text.AppendLine("  end");
        }
        if (report.Pipelines.Count == 0) text.AppendLine("  empty[\"No concrete pipeline resolved. Inspect JSON/text for candidates and diagnostics.\"]");
        // Explanations stay in the export as comments without inventing runtime graph edges.
        foreach (PipelineInspection pipeline in report.Pipelines)
            foreach (PipelineBehaviorAssessment behavior in pipeline.Behaviors)
                text.AppendLine($"  %% {Comment(behavior.Type)}: {behavior.Status}. {Comment(behavior.Explanation)}");
        foreach (PipelineBehaviorDetail behavior in report.Behaviors)
            foreach (PipelineExceptionRelationship relation in behavior.Flow.Exceptions.Concat(behavior.StreamFlow?.Exceptions ?? []))
                text.AppendLine($"  %% Exception {Comment(behavior.Component.FullName)}: {relation.Kind} {Comment(relation.ExceptionType ?? "finally")}, {relation.Coverage}.");
        return text.ToString().TrimEnd();
    }
    private static string Escape(string value) => Comment(value).Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    private static string Comment(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
}

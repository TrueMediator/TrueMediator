using Microsoft.CodeAnalysis;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed class PipelineInspectionBuilder(AnalysisType[] catalog, AnalysisType[] behaviors, List<AnalysisDiagnostic> diagnostics)
{
    internal PipelineInspection Build(PipelineRequestShape shape, RegistrationScope? scope, GeneratedDispatchModel? generated,
        PipelineConstraintEvaluator? constraints, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        GeneratedPipeline? native = generated?.Pipelines.FirstOrDefault(p => AnalysisSymbols.Key(p.Request) == AnalysisSymbols.Key(shape.Request) && p.Stream == shape.Stream);
        INamedTypeSymbol[] candidates = catalog.Where(c => c.Symbol.TypeKind == TypeKind.Class && !c.Symbol.IsAbstract && !AnalysisSymbols.Open(c.Symbol) &&
            (scope == null || scope.Assemblies.Any(a => a.Identity.Equals(c.Symbol.ContainingAssembly.Identity))) &&
            c.Symbol.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, shape.Stream ? "IStreamRequestHandler" : "IRequestHandler") &&
                AnalysisSymbols.Key(i.TypeArguments[0]) == AnalysisSymbols.Key(shape.Request) &&
                (shape.Void ? i.TypeArguments.Length == 1 : i.TypeArguments.Length == 2 && AnalysisSymbols.Key(i.TypeArguments[1]) == AnalysisSymbols.Key(shape.Response))))
            .Select(c => c.Symbol).ToArray();
        if (native != null) candidates = [native.Handler];
        bool complete = native != null && scope?.Valid == true && !shape.Request.IsAbstract && !AnalysisSymbols.Open(shape.Request);
        PipelineOrderEvidence evidence = complete ? PipelineOrderEvidence.SourceGenerated : scope?.DiscoveryKnown == true
            ? PipelineOrderEvidence.InferredFromConfiguration : PipelineOrderEvidence.Unknown;
        string explanation = complete ? "Order read from the trusted TrueMediator generator's dispatch output. Paths show nominal nesting and normal response unwinding; runtime branches, short circuits, and execution are not verified."
            : scope == null ? "No applicable composition root was discovered. Handler candidates and behavior declarations do not establish an executable pipeline."
            : !scope.DiscoveryKnown ? "Composition-root discovery or compilation is incomplete. The generated order cannot be treated as valid."
            : "A valid generated pipeline is unavailable. Any displayed order is inferred from configuration and is not an executable or runtime-verified pipeline.";
        var assessments = new List<PipelineBehaviorAssessment>();
        foreach (AnalysisType behavior in behaviors)
        {
            token.ThrowIfCancellationRequested();
            INamedTypeSymbol definition = behavior.Symbol.OriginalDefinition;
            BehaviorRegistration[] configured = scope?.Behaviors.Where(b => Same(b.Type, definition)).ToArray() ?? [];
            var occurrences = native?.Behaviors.Select((type, index) => (Type: type, Position: index + 1)).Where(b => Same(b.Type, definition)).ToArray() ?? [];
            BehaviorRegistration[] matchingKind = configured.Where(b => b.Stream == shape.Stream).ToArray();
            PipelineConstraintResult[] evaluations = matchingKind.Select(b => constraints?.Evaluate(b, shape)
                ?? new PipelineConstraintResult(null, null, [], "The composition root could not be evaluated.")).ToArray();
            PipelineBehaviorStatus status;
            string reason;
            if (occurrences.Length > 0 && complete)
            { status = PipelineBehaviorStatus.Included; reason = "Included in the generated pipeline in the displayed position(s). Generic constraints and request/response shape were accepted by TrueMediator."; }
            else if (scope == null || !scope.DiscoveryKnown)
            { status = PipelineBehaviorStatus.Unknown; reason = "No fully resolved composition root is available; inclusion and registration are unknown."; }
            else if (behavior.Symbol.IsAbstract)
            { status = PipelineBehaviorStatus.Excluded; reason = "Abstract behavior declarations cannot be instantiated as pipeline steps."; }
            else if (!behavior.Symbol.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, shape.Stream ? "IStreamPipelineBehavior" : "IPipelineBehavior")))
            { status = PipelineBehaviorStatus.Excluded; reason = shape.Stream ? "Implements an ordinary request behavior contract, not a stream behavior contract." : "Implements a stream behavior contract, not an ordinary request behavior contract."; }
            else if (PipelineTypes.AutomaticTransaction(definition))
            {
                bool marked = shape.Request.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "TrueMediator.EntityFrameworkCore.TransactionalAttribute");
                status = !marked ? PipelineBehaviorStatus.Excluded : PipelineBehaviorStatus.Unknown;
                reason = !marked ? "Automatic EF transaction behavior applies only to requests marked [Transactional]. This request is not marked; manual behavior registration is not required."
                    : "The request is transactional, but its generated transaction behavior/context is unavailable. Review the generator diagnostics.";
            }
            else if (configured.Length == 0)
            {
                status = PipelineBehaviorStatus.NotRegistered;
                reason = "Discovered behavior has no entry in this composition root. Assembly discovery alone does not register pipeline behaviors; manual/external container registrations are not verified.";
                Add("TMP001", FindingSeverity.Info, behavior, $"Behavior '{AnalysisSymbols.Display(definition)}' is not configured in this composition root.",
                    "Register it explicitly if it should run. An unused or shared behavior may intentionally be unregistered.");
            }
            else if (matchingKind.Length == 0)
            { status = PipelineBehaviorStatus.Excluded; reason = shape.Stream ? "Configured only for ordinary requests, not for the stream pipeline." : "Configured only for streams, not for the ordinary request pipeline."; }
            else if (evaluations.Length > 0 && evaluations.All(e => e.Compatible == false))
            { status = PipelineBehaviorStatus.Excluded; reason = string.Join(" ", evaluations.Select(e => e.Explanation).Distinct()); }
            else
            { status = PipelineBehaviorStatus.Unknown; reason = complete ? "Not present in the generated dispatch; a definitive exclusion reason could not be established." : "Configuration suggests a possible closure, but a valid generated pipeline is unavailable."; }
            bool duplicate = occurrences.Length > 1 || matchingKind.Length > 1;
            if (duplicate)
                Add("TMP002", FindingSeverity.Warning, behavior, $"Behavior '{AnalysisSymbols.Display(definition)}' has multiple registrations or occurrences for '{AnalysisSymbols.Display(shape.Request)}'.",
                    "Review repeated entries and their closed types. Repetition may be intentional; multiple configurations can target different requests.");
            assessments.Add(new PipelineBehaviorAssessment(AnalysisSymbols.Key(behavior.Symbol), AnalysisSymbols.Display(behavior.Symbol), status,
                occurrences.Select(o => AnalysisSymbols.Display(o.Type)).Concat(evaluations.Select(e => e.ClosedType).OfType<string>()).Distinct().ToArray(),
                occurrences.Select(o => o.Position).ToArray(), configured.Length, duplicate, reason,
                complete && occurrences.Length > 0 ? [] : evaluations.SelectMany(e => e.Issues).Distinct().Order(StringComparer.Ordinal).ToArray(),
                configured.Select(b => b.Location).OfType<SourceLocation>().Distinct().ToArray()));
        }
        var ordered = new List<INamedTypeSymbol>();
        if (native != null) ordered.AddRange(native.Behaviors);
        else if (scope?.DiscoveryKnown == true && constraints != null)
            foreach (BehaviorRegistration registration in scope.Behaviors.Where(b => b.Stream == shape.Stream))
                if (constraints.Evaluate(registration, shape).Compatible == true)
                    ordered.Add(registration.Type.IsUnboundGenericType ? registration.Type.OriginalDefinition.Construct(shape.Request, shape.Response) : registration.Type);
        INamedTypeSymbol? handler = native?.Handler ?? (candidates.Length == 1 ? candidates[0] : null);
        PipelineHandlerInfo[] handlers = candidates.Select(Handler).ToArray();
        var path = new List<PipelinePathStep> { new(0, "request", AnalysisSymbols.Key(shape.Request), AnalysisSymbols.Display(shape.Request), FindingLocations.From(shape.Request.Locations.FirstOrDefault())) };
        foreach (INamedTypeSymbol behavior in ordered)
            path.Add(new PipelinePathStep(path.Count, "behavior", FindId(behavior), AnalysisSymbols.Display(behavior), FindingLocations.From(behavior.Locations.FirstOrDefault())));
        path.Add(new PipelinePathStep(path.Count, handler == null ? "unresolved-handler" : "handler", handler == null ? null : FindId(handler),
            handler == null ? "(handler unresolved)" : AnalysisSymbols.Display(handler), FindingLocations.From(handler?.Locations.FirstOrDefault())));
        PipelinePathStep[] response = path.Skip(1).Reverse().Select((step, index) => step with { Position = index }).Append(new PipelinePathStep(path.Count - 1,
            shape.Stream ? "stream-to-caller" : "response-to-caller", null, shape.Void ? "void" : AnalysisSymbols.Display(shape.Response), null)).ToArray();
        return new PipelineInspection(AnalysisSymbols.Key(shape.Request), AnalysisSymbols.Display(shape.Request), shape.Void ? null : AnalysisSymbols.Display(shape.Response),
            shape.Stream, shape.Void, scope?.Id, scope?.Project.Path, evidence, complete, explanation,
            handler == null ? null : Handler(handler), handlers, assessments, path, response);

        bool Same(INamedTypeSymbol left, INamedTypeSymbol right) => AnalysisSymbols.Key(left.OriginalDefinition) == AnalysisSymbols.Key(right.OriginalDefinition);
        string? FindId(INamedTypeSymbol type) => catalog.FirstOrDefault(c => Same(c.Symbol, type)) is { } entry ? AnalysisSymbols.Key(entry.Symbol) : null;
        PipelineHandlerInfo Handler(INamedTypeSymbol type) => new(FindId(type) ?? AnalysisSymbols.Key(type), AnalysisSymbols.Display(type), FindingLocations.From(type.Locations.FirstOrDefault()));
        void Add(string id, FindingSeverity severity, AnalysisType behavior, string message, string recommendation)
        {
            diagnostics.Add(new AnalysisDiagnostic(id, severity, FindingConfidence.Potential, scope?.Project.Path ?? behavior.Project ?? "(unknown project)",
                message, recommendation, FindingLocations.From(behavior.Symbol.Locations.FirstOrDefault())));
        }
    }
}

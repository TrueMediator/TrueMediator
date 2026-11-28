using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed class PipelineConstraintEvaluator
{
    private readonly Dictionary<string, PipelineConstraintResult> results = new(StringComparer.Ordinal);
    private static readonly HashSet<string> ConstraintIds = new(StringComparer.Ordinal)
    { "CS0310", "CS0311", "CS0314", "CS0315", "CS0452", "CS0453", "CS8377", "CS8714", "CS8634", "CS8631", "CS9040" };

    internal PipelineConstraintEvaluator(RegistrationScope scope, PipelineRequestShape[] shapes, CancellationToken token)
    {
        var probes = new List<PipelineConstraintProbe>();
        foreach (PipelineRequestShape shape in shapes)
        {
            token.ThrowIfCancellationRequested();
            foreach (BehaviorRegistration registration in scope.Behaviors.Where(b => b.Stream == shape.Stream))
            {
                string key = Key(registration, shape);
                if (results.ContainsKey(key)) continue;
                INamedTypeSymbol definition = registration.Type.OriginalDefinition;
                if (AnalysisSymbols.Open(shape.Request) || shape.Request.IsAbstract)
                { results[key] = new(null, null, [], "The request is abstract or open generic; no concrete closure can be checked."); continue; }
                if (definition.TypeKind != TypeKind.Class || definition.IsAbstract || definition.IsStatic)
                { results[key] = new(false, null, [], "A pipeline behavior must be a concrete class."); continue; }
                INamedTypeSymbol closed = registration.Type;
                if (registration.Type.IsUnboundGenericType)
                {
                    if (definition.Arity != 2 || definition.ContainingType != null)
                    { results[key] = new(false, null, [], "An open registered behavior must have exactly two parameters in request/response order and cannot be nested."); continue; }
                    closed = definition.Construct(shape.Request, shape.Response);
                }
                else if (AnalysisSymbols.Open(closed))
                { results[key] = new(null, null, [], "The behavior's type arguments are not fully resolved."); continue; }
                bool matches = closed.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, shape.Stream ? "IStreamPipelineBehavior" : "IPipelineBehavior") &&
                    AnalysisSymbols.Key(i.TypeArguments[0]) == AnalysisSymbols.Key(shape.Request) && AnalysisSymbols.Key(i.TypeArguments[1]) == AnalysisSymbols.Key(shape.Response));
                results[key] = new(matches, AnalysisSymbols.Display(closed), [], matches ? "The closed contract matches the selected request and response."
                    : "The behavior contract targets a different request/response shape, or its generic parameters are in the wrong order.");
                if (!registration.Type.IsUnboundGenericType) continue;
                string name = closed.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
                    SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
                probes.Add(new PipelineConstraintProbe(key, closed, $"private {name} field{probes.Count};"));
            }
        }
        if (probes.Count == 0) return;
        var parse = (CSharpParseOptions)scope.Project.Compilation.SyntaxTrees.First().Options;
        var tree = CSharpSyntaxTree.ParseText("#nullable enable\ninternal class __TrueMediatorPipelineInspectorProbes {\n" +
            string.Join('\n', probes.Select(p => p.Source)) + "\n}", parse, cancellationToken: token);
        Diagnostic[] diagnostics = scope.Project.Compilation.AddSyntaxTrees(tree).GetDiagnostics(token).Where(d => d.Location.SourceTree == tree &&
            (d.Severity == DiagnosticSeverity.Error || ConstraintIds.Contains(d.Id))).ToArray();
        for (int index = 0; index < probes.Count; index++)
        {
            Diagnostic[] failures = diagnostics.Where(d => d.Location.GetLineSpan().StartLinePosition.Line - 2 == index).ToArray();
            if (failures.Length == 0) continue;
            PipelineConstraintResult previous = results[probes[index].Key];
            bool constraints = failures.Any(d => ConstraintIds.Contains(d.Id));
            results[probes[index].Key] = previous with
            {
                Compatible = constraints ? false : null,
                Issues = failures.Select(d => $"{d.Id}: {d.GetMessage()}").Distinct().Order(StringComparer.Ordinal).ToArray(),
                Explanation = constraints ? "Generic constraints exclude this request/response closure." : "The proposed closure could not be bound in this composition root."
            };
        }
    }

    internal PipelineConstraintResult Evaluate(BehaviorRegistration registration, PipelineRequestShape shape) => results.GetValueOrDefault(Key(registration, shape))
        ?? new PipelineConstraintResult(null, null, [], "No compatible registered request/stream behavior entry could be resolved.");

    private static string Key(BehaviorRegistration registration, PipelineRequestShape shape) => AnalysisSymbols.Key(registration.Type) + ":" + shape.Stream + ":" +
        AnalysisSymbols.Key(shape.Request) + ":" + AnalysisSymbols.Display(shape.Response);
}

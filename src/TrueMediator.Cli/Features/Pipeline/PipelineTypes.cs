using Microsoft.CodeAnalysis;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal static class PipelineTypes
{
    internal static bool Behavior(INamedTypeSymbol type) => type.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "IPipelineBehavior") || AnalysisSymbols.Contract(i, "IStreamPipelineBehavior"));
    internal static bool Request(INamedTypeSymbol type) => AnalysisSymbols.MessageContracts(type).Length > 0;
    internal static bool Handler(INamedTypeSymbol type) => type.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "IRequestHandler") || AnalysisSymbols.Contract(i, "IStreamRequestHandler"));
    internal static bool Relevant(INamedTypeSymbol type) => Behavior(type) || Request(type) || Handler(type);
    internal static bool Namespace(INamedTypeSymbol type, string? ns) => string.IsNullOrWhiteSpace(ns) ||
        type.ContainingNamespace.ToDisplayString().Equals(ns.TrimEnd('.'), StringComparison.OrdinalIgnoreCase) ||
        type.ContainingNamespace.ToDisplayString().StartsWith(ns.TrimEnd('.') + ".", StringComparison.OrdinalIgnoreCase);
    internal static bool AutomaticTransaction(INamedTypeSymbol type) => type.OriginalDefinition.MetadataName == "EntityFrameworkTransactionBehavior`3" &&
        type.ContainingNamespace.ToDisplayString() == "TrueMediator.EntityFrameworkCore" && type.ContainingAssembly.Name == "TrueMediator.EntityFrameworkCore";

    internal static PipelineCandidate Candidate(AnalysisType component) => new(AnalysisSymbols.Key(component.Symbol), component.Symbol.Name,
        AnalysisSymbols.Display(component.Symbol), component.Project, component.External, component.Symbol.IsAbstract, AnalysisSymbols.Open(component.Symbol),
        component.Symbol.Locations.Select(FindingLocations.From).OfType<SourceLocation>().Distinct().OrderBy(l => l.File, StringComparer.Ordinal).ThenBy(l => l.Line).ThenBy(l => l.Column).ToArray());

    internal static AnalysisType[] Select(AnalysisType[] candidates, string? query)
    {
        if (query == null) return candidates;
        AnalysisType[] exact = candidates.Where(c => AnalysisSymbols.Key(c.Symbol).Equals(query, StringComparison.OrdinalIgnoreCase) ||
            AnalysisSymbols.Display(c.Symbol).Equals(query, StringComparison.OrdinalIgnoreCase) || c.Symbol.Name.Equals(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        return exact.Length > 0 ? exact : candidates.Where(c => AnalysisSymbols.Display(c.Symbol).Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    internal static PipelineSelection Selection(string? query, int count) => query == null ? PipelineSelection.All : count == 0 ? PipelineSelection.NotFound
        : count == 1 ? PipelineSelection.Single : PipelineSelection.Ambiguous;

    internal static string[] Constraints(INamedTypeSymbol type) => type.TypeParameters.Select(parameter =>
    {
        var constraints = new List<string>();
        if (parameter.HasUnmanagedTypeConstraint) constraints.Add("unmanaged");
        else if (parameter.HasValueTypeConstraint) constraints.Add("struct");
        if (parameter.HasReferenceTypeConstraint) constraints.Add(parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
        if (parameter.HasNotNullConstraint) constraints.Add("notnull");
        constraints.AddRange(parameter.ConstraintTypes.Select(AnalysisSymbols.Display));
        if (parameter.HasConstructorConstraint) constraints.Add("new()");
        return constraints.Count == 0 ? null : $"{parameter.Name}: {string.Join(", ", constraints)}";
    }).OfType<string>().ToArray();
}

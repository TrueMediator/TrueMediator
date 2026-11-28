using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Common.Analysis;

internal static class RegistrationReader
{
    internal static RegistrationScope[] Read(AnalysisProject[] projects, List<AnalysisDiagnostic> diagnostics, CancellationToken token)
    {
        var result = new List<RegistrationScope>();
        foreach (AnalysisProject project in projects)
        {
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                token.ThrowIfCancellationRequested();
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (InvocationExpressionSyntax call in tree.GetRoot(token).DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Where(c => AnalysisSymbols.CallName(c) == "AddTrueMediator" && AnalysisSymbols.ServiceCollectionCall(c, model)))
                {
                    var assemblies = new Dictionary<string, IAssemblySymbol>(StringComparer.Ordinal)
                    { [project.Compilation.Assembly.Identity.ToString()] = project.Compilation.Assembly };
                    var behaviors = new List<BehaviorRegistration>();
                    INamedTypeSymbol? strategy = project.Compilation.GetTypeByMetadataName("TrueMediator.SequentialNotificationExecutionStrategy");
                    bool known = !diagnostics.Any(d => d.Project == project.Path && d.Id is "TM001" or "TMA000");
                    bool valid = known && !diagnostics.Any(d => d.Project == project.Path && d.Severity == FindingSeverity.Error);
                    // A fluent chain's outer invocation is visited first by DescendantNodes.
                    // End positions restore the actual left-to-right configuration order.
                    foreach (InvocationExpressionSyntax option in call.DescendantNodes().OfType<InvocationExpressionSyntax>().OrderBy(c => c.Span.End))
                    {
                        string name = AnalysisSymbols.CallName(option);
                        if (option.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } && generic.TypeArgumentList.Arguments.Count == 1 &&
                            model.GetTypeInfo(generic.TypeArgumentList.Arguments[0], token).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } marker)
                        {
                            if (name == "AddHandlersFromAssemblyContaining") assemblies[marker.ContainingAssembly.Identity.ToString()] = marker.ContainingAssembly;
                            if (name == "UseNotificationExecutionStrategy") strategy = marker;
                        }
                        if (name == "RegisterServicesFromAssembly" && option.ArgumentList.Arguments.FirstOrDefault()?.Expression is
                            MemberAccessExpressionSyntax { Expression: TypeOfExpressionSyntax typeOf } && model.GetTypeInfo(typeOf.Type, token).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } type)
                            assemblies[type.ContainingAssembly.Identity.ToString()] = type.ContainingAssembly;
                        if (name is "AddOpenBehavior" or "AddPipelineBehavior" or "AddStreamPipelineBehavior" &&
                            option.ArgumentList.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax behaviorSyntax &&
                            model.GetTypeInfo(behaviorSyntax.Type, token).Type is INamedTypeSymbol behavior)
                            behaviors.Add(new BehaviorRegistration(behavior, name == "AddStreamPipelineBehavior", FindingLocations.From(
                                option.Expression is MemberAccessExpressionSyntax member ? member.Name.GetLocation() : option.GetLocation())));
                    }
                    SourceLocation? location = FindingLocations.From(call.GetLocation());
                    string id = $"{project.Path}::{location?.File}:{location?.Line}:{location?.Column}";
                    result.Add(new RegistrationScope(id, project, known, valid,
                        assemblies.Values.OrderBy(a => a.Identity.ToString(), StringComparer.Ordinal).ToArray(), behaviors, strategy, location));
                }
            }
        }
        return result.OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();
    }
}

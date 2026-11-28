using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Common.Analysis;

internal static class TypeCatalog
{
    internal static AnalysisType[] Read(AnalysisProject[] projects, RegistrationScope[] scopes, GeneratedDispatchModel[] generated, Func<INamedTypeSymbol, bool> include, CancellationToken token)
    {
        var catalog = new Dictionary<string, AnalysisType>(StringComparer.Ordinal);
        foreach (AnalysisProject project in projects)
        {
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                token.ThrowIfCancellationRequested();
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (BaseTypeDeclarationSyntax declaration in tree.GetRoot(token).DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                    if (model.GetDeclaredSymbol(declaration, token) is INamedTypeSymbol type) Add(type, project.Path);
            }
        }
        foreach (RegistrationScope scope in scopes)
        {
            // Only explicitly included metadata assemblies are traversed, not every framework/package reference.
            foreach (IAssemblySymbol assembly in scope.Assemblies.Where(a => !projects.Any(p => p.Compilation.Assembly.Identity.Equals(a.Identity))))
                foreach (INamedTypeSymbol type in Types(assembly.GlobalNamespace)) Add(type, null);
            foreach (BehaviorRegistration behavior in scope.Behaviors) Add(behavior.Type.OriginalDefinition, Owner(behavior.Type));
            if (scope.Strategy != null) Add(scope.Strategy, Owner(scope.Strategy));
        }
        foreach (GeneratedDispatchModel model in generated)
        {
            foreach (GeneratedPipeline pipeline in model.Pipelines)
            {
                Add(pipeline.Handler.OriginalDefinition, Owner(pipeline.Handler));
                if (pipeline.Request is INamedTypeSymbol request) Add(request, Owner(request));
                foreach (INamedTypeSymbol behavior in pipeline.Behaviors) Add(behavior.OriginalDefinition, Owner(behavior));
            }
            foreach (INamedTypeSymbol subscriber in model.Subscribers.Values.SelectMany(s => s)) Add(subscriber.OriginalDefinition, Owner(subscriber));
        }
        // A source handler can target a message from a binary dependency without opting that
        // dependency into assembly discovery. Keep the referenced message in the catalog too.
        foreach (AnalysisType entry in catalog.Values.ToArray())
            foreach (INamedTypeSymbol contract in entry.Symbol.AllInterfaces.Where(AnalysisSymbols.HandlerContract))
                if (contract.TypeArguments[0] is INamedTypeSymbol { TypeKind: not TypeKind.Error } message) Add(message, Owner(message));
        return catalog.Values.OrderBy(e => AnalysisSymbols.Display(e.Symbol), StringComparer.Ordinal)
            .ThenBy(e => AnalysisSymbols.Key(e.Symbol), StringComparer.Ordinal).ToArray();

        string? Owner(INamedTypeSymbol type) => projects.FirstOrDefault(p => p.Compilation.Assembly.Identity.Equals(type.ContainingAssembly?.Identity))?.Path;
        void Add(INamedTypeSymbol type, string? project)
        {
            token.ThrowIfCancellationRequested();
            if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || !include(type)) return;
            catalog.TryAdd(AnalysisSymbols.Key(type), new AnalysisType(project, type, project == null));
        }
        IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space)
        {
            foreach (INamespaceSymbol child in space.GetNamespaceMembers()) foreach (INamedTypeSymbol type in Types(child)) yield return type;
            foreach (INamedTypeSymbol type in space.GetTypeMembers())
            {
                yield return type;
                foreach (INamedTypeSymbol nested in Nested(type)) yield return nested;
            }
        }
        IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol parent)
        {
            foreach (INamedTypeSymbol nested in parent.GetTypeMembers())
            {
                token.ThrowIfCancellationRequested();
                yield return nested;
                foreach (INamedTypeSymbol deeper in Nested(nested)) yield return deeper;
            }
        }
    }
}

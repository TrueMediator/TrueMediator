using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Features.Explorer;

internal static class ExplorerGeneratedReader
{
    internal static ExplorerGeneratedModel Read(ExplorerRegistrationScope scope, CancellationToken token)
    {
        var registered = new HashSet<string>(StringComparer.Ordinal);
        var pipelines = new List<ExplorerGeneratedPipeline>();
        var subscribers = new Dictionary<string, IReadOnlyList<INamedTypeSymbol>>(StringComparer.Ordinal);
        foreach (SyntaxTree tree in scope.Project.Compilation.SyntaxTrees.Where(t => t.FilePath.StartsWith("TrueMediator.SourceGenerator/", StringComparison.Ordinal) ||
            t.FilePath.StartsWith("TrueMediator.SourceGenerator\\", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            SemanticModel model = scope.Project.Compilation.GetSemanticModel(tree);
            SyntaxNode root = tree.GetRoot(token);
            foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (ExplorerSymbols.CallName(call) is "TryAddTransient" or "TryAddScoped" or "TryAddSingleton" &&
                    model.GetSymbolInfo(call, token).Symbol is IMethodSymbol method)
                    foreach (INamedTypeSymbol type in method.TypeArguments.OfType<INamedTypeSymbol>()) registered.Add(ExplorerSymbols.Key(type.OriginalDefinition));
            }
            foreach (ClassDeclarationSyntax dispatcher in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                bool request = dispatcher.Identifier.ValueText.StartsWith("__TrueMediatorRequest", StringComparison.Ordinal);
                bool notification = dispatcher.Identifier.ValueText.StartsWith("__TrueMediatorNotification", StringComparison.Ordinal);
                if (!request && !notification) continue;
                ITypeSymbol? message = null; ITypeSymbol? response = null; INamedTypeSymbol? handler = null;
                bool stream = false;
                var behaviors = new List<(string Name, INamedTypeSymbol Type)>();
                var observers = new List<INamedTypeSymbol>();
                foreach (VariableDeclarationSyntax variable in dispatcher.DescendantNodes().OfType<VariableDeclarationSyntax>())
                {
                    if (model.GetTypeInfo(variable.Type, token).Type is not INamedTypeSymbol contract) continue;
                    bool handles = ExplorerSymbols.HandlerContract(contract);
                    bool behavior = ExplorerSymbols.Contract(contract, "IPipelineBehavior") || ExplorerSymbols.Contract(contract, "IStreamPipelineBehavior");
                    if (!handles && !behavior) continue;
                    foreach (VariableDeclaratorSyntax value in variable.Variables)
                    {
                        if (value.Initializer?.Value is not InvocationExpressionSyntax call ||
                            model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol { TypeArguments.Length: 1 } resolution || resolution.TypeArguments[0] is not INamedTypeSymbol implementation) continue;
                        message = contract.TypeArguments[0];
                        if (ExplorerSymbols.Contract(contract, "INotificationHandler")) observers.Add(implementation);
                        else if (behavior) behaviors.Add((value.Identifier.ValueText, implementation));
                        else
                        {
                            handler = implementation;
                            response = contract.TypeArguments.Length > 1 ? contract.TypeArguments[1] : scope.Project.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.Unit");
                            stream = contract.Name == "IStreamRequestHandler";
                        }
                    }
                }
                if (request && message != null && response != null && handler != null)
                    pipelines.Add(new ExplorerGeneratedPipeline(scope.Id, message, response, stream, handler,
                        behaviors.OrderBy(b => int.TryParse(b.Name.AsSpan("behavior".Length), out int i) ? i : int.MaxValue).Select(b => b.Type).ToArray()));
                if (notification && message != null) subscribers[ExplorerSymbols.Key(message)] = observers;
            }
        }
        return new ExplorerGeneratedModel(scope.Id, registered, pipelines, subscribers);
    }
}

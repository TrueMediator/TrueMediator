using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

internal static class ExplorerCallReader
{
    internal static ExplorerInvocation[] Read(AnalysisProject[] projects, CancellationToken token)
    {
        var calls = new List<ExplorerInvocation>();
        foreach (AnalysisProject project in projects)
        {
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                token.ThrowIfCancellationRequested();
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (InvocationExpressionSyntax call in tree.GetRoot(token).DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    string operation = ExplorerSymbols.CallName(call);
                    if (operation is not ("Send" or "Publish" or "CreateStream") || !MediatorCall(call, model, token)) continue;
                    ArgumentSyntax? argument = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText is "request" or "notification")
                        ?? call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon == null);
                    ExpressionSyntax? original = argument?.Expression;
                    ExpressionSyntax? expression = original;
                    while (expression is ParenthesizedExpressionSyntax or CastExpressionSyntax)
                    {
                        if (expression is CastExpressionSyntax cast && model.GetOperation(cast, token) is IConversionOperation { OperatorMethod: not null }) break;
                        expression = expression is ParenthesizedExpressionSyntax parent ? parent.Expression : ((CastExpressionSyntax)expression).Expression;
                    }
                    ITypeSymbol? message = expression == null ? null : model.GetTypeInfo(expression, token).Type;
                    if (original != expression && original != null && (message is not INamedTypeSymbol named ||
                        !named.AllInterfaces.Any(i => ExplorerSymbols.Contract(i, "IRequest") || ExplorerSymbols.Contract(i, "IStreamRequest") || ExplorerSymbols.Contract(i, "INotification"))))
                        message = model.GetTypeInfo(original, token).Type;
                    bool concrete = message is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsAbstract: false };
                    string explanation = concrete ? "Resolved from the static message expression; application code was not executed."
                        : "The static argument type does not identify a concrete message. Runtime message selection is unresolved.";
                    calls.Add(new ExplorerInvocation(message, new ExplorerCallSite(operation, project.Path,
                        model.GetEnclosingSymbol(call.SpanStart, token)?.ToDisplayString(), message == null ? "(unresolved)" : ExplorerSymbols.Display(message),
                        concrete ? ExplorerResolution.Resolved : ExplorerResolution.Unknown, explanation, FindingLocations.From(call.GetLocation()))));
                }
            }
        }
        return calls.OrderBy(c => c.Site.Project, StringComparer.Ordinal).ThenBy(c => c.Site.Location?.File, StringComparer.Ordinal)
            .ThenBy(c => c.Site.Location?.Line).ThenBy(c => c.Site.Location?.Column).ToArray();
    }

    private static bool MediatorCall(InvocationExpressionSyntax call, SemanticModel model, CancellationToken token)
    {
        if (call.Expression is not MemberAccessExpressionSyntax member || model.GetTypeInfo(member.Expression, token).Type is not INamedTypeSymbol receiver) return false;
        INamedTypeSymbol[] contracts = receiver.AllInterfaces.Append(receiver).Where(i => ExplorerSymbols.Contract(i, "ISender") ||
            ExplorerSymbols.Contract(i, "IMediator") || ExplorerSymbols.Contract(i, "IPublisher")).ToArray();
        if (contracts.Length == 0) return false;
        if (model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol method) return true;
        if (contracts.Any(c => SymbolEqualityComparer.Default.Equals(c, method.ContainingType))) return true;
        return contracts.SelectMany(c => c.GetMembers(method.Name)).Any(m =>
            receiver.FindImplementationForInterfaceMember(m) is IMethodSymbol implementation &&
            SymbolEqualityComparer.Default.Equals(implementation.OriginalDefinition, method.OriginalDefinition));
    }
}

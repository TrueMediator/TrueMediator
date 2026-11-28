using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Common.Analysis;

internal static class AnalysisSymbols
{
    internal static string Key(ITypeSymbol type) => (type.ContainingAssembly?.Identity.ToString() ?? "?") + "::" + type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    internal static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier))
        .Replace("global::", "", StringComparison.Ordinal);
    internal static bool Contract(INamedTypeSymbol type, string name) => type.Name == name &&
        type.ContainingNamespace.ToDisplayString() == "TrueMediator.Contracts" && type.ContainingAssembly?.Name == "TrueMediator.Contracts";
    internal static bool Open(INamedTypeSymbol type) => type.IsUnboundGenericType || type.TypeArguments.Any(OpenArgument)
        || type.ContainingType is { } parent && Open(parent);

    private static bool OpenArgument(ITypeSymbol type) => type is ITypeParameterSymbol || type is INamedTypeSymbol named && Open(named)
        || type is IArrayTypeSymbol array && OpenArgument(array.ElementType);
    internal static string CallName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => ""
    };
    internal static bool ServiceCollectionCall(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (call.Expression is not MemberAccessExpressionSyntax member) return false;
        ITypeSymbol? type = model.GetTypeInfo(member.Expression).Type;
        return type?.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.IServiceCollection" ||
            type?.AllInterfaces.Any(i => i.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.IServiceCollection") == true;
    }
    internal static bool HandlerContract(INamedTypeSymbol type) => Contract(type, "IRequestHandler") || Contract(type, "IStreamRequestHandler") || Contract(type, "INotificationHandler");
    internal static INamedTypeSymbol[] MessageContracts(INamedTypeSymbol type) => type.AllInterfaces
        .Where(i => Contract(i, "IRequest") || Contract(i, "IStreamRequest")).ToArray();
}

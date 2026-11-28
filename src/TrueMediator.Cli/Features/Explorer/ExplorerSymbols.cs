using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Features.Explorer;

internal static class ExplorerSymbols
{
    internal static string Key(ITypeSymbol type) => (type.ContainingAssembly?.Identity.ToString() ?? "?") + "::" + type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    internal static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier))
        .Replace("global::", "", StringComparison.Ordinal);
    internal static bool Contract(INamedTypeSymbol type, string name) => type.Name == name &&
        type.ContainingNamespace.ToDisplayString() == "TrueMediator.Contracts" && type.ContainingAssembly?.Name == "TrueMediator.Contracts";
    internal static bool Open(INamedTypeSymbol type) => type.TypeParameters.Length > 0 || type.ContainingType is { } parent && Open(parent);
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
    internal static ExplorerComponentKind[] Kinds(INamedTypeSymbol type)
    {
        var kinds = new HashSet<ExplorerComponentKind>();
        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            if (contract.ContainingNamespace.ToDisplayString() == "TrueMediator" && contract.ContainingAssembly?.Name == "TrueMediator" && contract.Name == "INotificationExecutionStrategy")
                kinds.Add(ExplorerComponentKind.NotificationStrategy);
            if (contract.ContainingNamespace.ToDisplayString() != "TrueMediator.Contracts" || contract.ContainingAssembly?.Name != "TrueMediator.Contracts") continue;
            ExplorerComponentKind? kind = contract.Name switch
            {
                "IRequest" => ExplorerComponentKind.Request,
                "ICommand" => ExplorerComponentKind.Command,
                "IQuery" => ExplorerComponentKind.Query,
                "IStreamRequest" => ExplorerComponentKind.StreamRequest,
                "IRequestHandler" => ExplorerComponentKind.RequestHandler,
                "IStreamRequestHandler" => ExplorerComponentKind.StreamHandler,
                "INotification" => ExplorerComponentKind.Notification,
                "INotificationHandler" => ExplorerComponentKind.NotificationHandler,
                "IPipelineBehavior" => ExplorerComponentKind.Behavior,
                "IStreamPipelineBehavior" => ExplorerComponentKind.StreamBehavior,
                _ => null
            };
            if (kind != null) kinds.Add(kind.Value);
        }
        return kinds.Order().ToArray();
    }
    internal static bool HandlerContract(INamedTypeSymbol type) => Contract(type, "IRequestHandler") || Contract(type, "IStreamRequestHandler") || Contract(type, "INotificationHandler");
    internal static INamedTypeSymbol[] MessageContracts(INamedTypeSymbol type) => type.AllInterfaces
        .Where(i => Contract(i, "IRequest") || Contract(i, "IStreamRequest")).ToArray();
}

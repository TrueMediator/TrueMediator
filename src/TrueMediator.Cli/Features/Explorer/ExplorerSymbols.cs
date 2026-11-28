using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal static class ExplorerSymbols
{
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
}

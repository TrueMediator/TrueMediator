using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerBehaviorRegistration(INamedTypeSymbol Type, bool Stream);

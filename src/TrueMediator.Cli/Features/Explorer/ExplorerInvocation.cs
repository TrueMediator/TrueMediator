using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerInvocation(ITypeSymbol? Message, ExplorerCallSite Site);

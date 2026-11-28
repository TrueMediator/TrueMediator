using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerCatalogEntry(string? Project, INamedTypeSymbol Symbol, bool External);

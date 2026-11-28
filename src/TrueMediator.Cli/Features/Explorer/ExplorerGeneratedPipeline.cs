using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerGeneratedPipeline(string Scope, ITypeSymbol Request, ITypeSymbol Response,
    bool Stream, INamedTypeSymbol Handler, IReadOnlyList<INamedTypeSymbol> Behaviors);

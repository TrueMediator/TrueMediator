using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record GeneratedPipeline(string Scope, ITypeSymbol Request, ITypeSymbol Response,
    bool Stream, INamedTypeSymbol Handler, IReadOnlyList<INamedTypeSymbol> Behaviors);

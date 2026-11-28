using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerGeneratedModel(string Scope, IReadOnlySet<string> RegisteredTypes,
    IReadOnlyList<ExplorerGeneratedPipeline> Pipelines,
    IReadOnlyDictionary<string, IReadOnlyList<INamedTypeSymbol>> Subscribers);

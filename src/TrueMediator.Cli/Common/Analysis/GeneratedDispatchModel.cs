using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record GeneratedDispatchModel(string Scope, IReadOnlySet<string> RegisteredTypes,
    IReadOnlyList<GeneratedPipeline> Pipelines,
    IReadOnlyDictionary<string, IReadOnlyList<INamedTypeSymbol>> Subscribers);

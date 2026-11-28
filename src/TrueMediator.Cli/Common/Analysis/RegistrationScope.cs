using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record RegistrationScope(string Id, AnalysisProject Project, bool DiscoveryKnown,
    bool Valid, IReadOnlyList<IAssemblySymbol> Assemblies, IReadOnlyList<BehaviorRegistration> Behaviors,
    INamedTypeSymbol? Strategy, SourceLocation? Location);

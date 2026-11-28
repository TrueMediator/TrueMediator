using TrueMediator.Cli.Common.Analysis;
using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed record ExplorerRegistrationScope(string Id, AnalysisProject Project, bool DiscoveryKnown,
    bool Valid, IReadOnlyList<IAssemblySymbol> Assemblies, IReadOnlyList<ExplorerBehaviorRegistration> Behaviors,
    INamedTypeSymbol? Strategy, SourceLocation? Location);

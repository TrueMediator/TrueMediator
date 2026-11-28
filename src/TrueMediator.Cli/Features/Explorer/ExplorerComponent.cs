using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerComponent(string Id, string Name, string FullName, string Namespace,
    string? Project, string Assembly, bool External, bool Abstract, bool OpenGeneric,
    IReadOnlyList<ExplorerComponentKind> Kinds, IReadOnlyList<string> Contracts,
    IReadOnlyList<SourceLocation> Locations, IReadOnlyList<ExplorerMessage> Messages,
    IReadOnlyList<ExplorerDependency> Dependencies, IReadOnlyList<ExplorerRelationship> Relationships,
    IReadOnlyList<ExplorerRegistration> Registrations, IReadOnlyList<ExplorerCallSite> Dispatches,
    IReadOnlyList<ExplorerCallSite> Publishes, IReadOnlyList<ExplorerPipeline> Pipelines);

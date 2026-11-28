using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineCandidate(string Id, string Name, string FullName, string? Project,
    bool External, bool Abstract, bool OpenGeneric, IReadOnlyList<SourceLocation> Locations);

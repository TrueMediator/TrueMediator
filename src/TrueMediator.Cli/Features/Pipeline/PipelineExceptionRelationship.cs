using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineExceptionRelationship(string Kind, string? ExceptionType, string? Filter,
    PipelineExceptionCoverage Coverage, IReadOnlyList<string> Actions, bool HasFinally, SourceLocation? Location);

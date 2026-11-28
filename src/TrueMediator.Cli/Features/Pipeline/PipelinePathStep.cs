using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelinePathStep(int Position, string Kind, string? ComponentId, string Type, SourceLocation? Location);

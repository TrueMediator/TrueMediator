using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineHandlerInfo(string Id, string Type, SourceLocation? Location);

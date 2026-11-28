using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineDependency(string Type, string Name, bool Optional, SourceLocation? Location);

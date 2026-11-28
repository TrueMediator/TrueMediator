using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineCondition(string Kind, string Expression, bool GuardsContinuation,
    bool PotentialEarlyExit, SourceLocation? Location);

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineBehaviorFlow(bool SourceAvailable, PipelineContinuationUse ContinuationUse,
    bool? Conditional, bool? PotentialShortCircuit, IReadOnlyList<PipelineCondition> Conditions,
    IReadOnlyList<PipelineExceptionRelationship> Exceptions, string Explanation);

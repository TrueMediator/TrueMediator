using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineReport(string Target, bool InputsComplete, string? RequestQuery,
    string? BehaviorQuery, PipelineSelection RequestSelection, PipelineSelection BehaviorSelection,
    IReadOnlyList<PipelineCandidate> RequestCandidates, IReadOnlyList<PipelineCandidate> BehaviorCandidates,
    IReadOnlyList<PipelineScopeInfo> Scopes, IReadOnlyList<PipelineInspection> Pipelines,
    IReadOnlyList<PipelineBehaviorDetail> Behaviors, IReadOnlyList<AnalysisDiagnostic> Diagnostics)
{
    public bool Complete => InputsComplete && Pipelines.All(p => p.Complete) && (Pipelines.Count > 0 || Scopes.All(s => s.Valid));
    public bool BehaviorFlowComplete => Behaviors.All(b => b.Flow.SourceAvailable && b.Flow.ContinuationUse is not (PipelineContinuationUse.Delegated or PipelineContinuationUse.Unknown)
        && (b.StreamFlow == null || b.StreamFlow.SourceAvailable && b.StreamFlow.ContinuationUse is not (PipelineContinuationUse.Delegated or PipelineContinuationUse.Unknown)));
    public bool RuntimeVerified => false;
}

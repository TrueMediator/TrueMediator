namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineInspection(string RequestId, string RequestType, string? ResponseType,
    bool IsStream, bool ReturnsVoid, string? Scope, string? Project, PipelineOrderEvidence OrderEvidence,
    bool Complete, string Explanation, PipelineHandlerInfo? Handler, IReadOnlyList<PipelineHandlerInfo> HandlerCandidates,
    IReadOnlyList<PipelineBehaviorAssessment> Behaviors, IReadOnlyList<PipelinePathStep> RequestPath,
    IReadOnlyList<PipelinePathStep> ResponsePath)
{
    public bool RuntimeVerified => false;
}

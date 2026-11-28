namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineBehaviorDetail(PipelineCandidate Component, IReadOnlyList<string> Contracts,
    IReadOnlyList<string> GenericConstraints, IReadOnlyList<PipelineDependency> Dependencies,
    PipelineBehaviorFlow Flow, IReadOnlyList<PipelineBehaviorRegistrationInfo> Registrations, PipelineBehaviorFlow? StreamFlow = null);

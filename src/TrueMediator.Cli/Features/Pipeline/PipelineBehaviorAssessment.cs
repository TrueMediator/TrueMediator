using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineBehaviorAssessment(string BehaviorId, string Type, PipelineBehaviorStatus Status,
    IReadOnlyList<string> ClosedTypes, IReadOnlyList<int> Positions, int ConfiguredCount, bool PotentialDuplicate,
    string Explanation, IReadOnlyList<string> ConstraintIssues, IReadOnlyList<SourceLocation> RegistrationLocations);

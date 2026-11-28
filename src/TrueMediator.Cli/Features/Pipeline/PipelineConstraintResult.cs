namespace TrueMediator.Cli.Features.Pipeline;

internal sealed record PipelineConstraintResult(bool? Compatible, string? ClosedType,
    IReadOnlyList<string> Issues, string Explanation);

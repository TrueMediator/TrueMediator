namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineOptions(string? Project = null, string? Namespace = null,
    string? Behavior = null, PipelineOutputFormat Format = PipelineOutputFormat.Text, string? Framework = null);

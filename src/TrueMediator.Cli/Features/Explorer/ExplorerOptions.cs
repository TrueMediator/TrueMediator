namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerOptions(string? Project = null, string? Namespace = null,
    ExplorerComponentKind? Type = null, ExplorerOutputFormat Format = ExplorerOutputFormat.Text,
    string? Framework = null);

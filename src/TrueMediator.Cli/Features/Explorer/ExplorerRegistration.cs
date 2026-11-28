using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerRegistration(string? Scope, string? Project, ExplorerRegistrationStatus Status,
    string Explanation, SourceLocation? Location);

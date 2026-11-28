using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Lint;

public sealed record Lint(string? Target) : IRequest<CliResult>;

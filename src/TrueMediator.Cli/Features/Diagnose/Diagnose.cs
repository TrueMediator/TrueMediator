using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Diagnose;

public sealed record Diagnose(string? Target) : IRequest<CliResult>;

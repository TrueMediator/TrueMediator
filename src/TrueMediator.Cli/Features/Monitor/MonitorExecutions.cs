using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Monitor;

public sealed record MonitorExecutions(string? Target) : IRequest<CliResult>;

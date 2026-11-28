using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record Pipeline(string? Target) : IRequest<CliResult>;

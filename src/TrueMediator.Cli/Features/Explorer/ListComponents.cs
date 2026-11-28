using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record ListComponents(string? Target) : IRequest<CliResult>;

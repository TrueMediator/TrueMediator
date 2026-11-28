using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Generate;

public sealed record Generate(string? Target) : IRequest<CliResult>;

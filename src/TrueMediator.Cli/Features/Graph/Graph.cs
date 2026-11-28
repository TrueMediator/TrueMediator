using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Graph;

public sealed record Graph(string? Target) : IRequest<CliResult>;

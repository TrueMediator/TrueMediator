using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Explorer;

public sealed record Search(string? Target, string Query, ExplorerOptions? Options = null) : IRequest<CliResult>;

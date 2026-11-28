using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Docs;

public sealed record Docs(string? Target) : IRequest<CliResult>;

using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record Pipeline(string? Target, string? Request = null, PipelineOptions? Options = null) : IRequest<CliResult>;

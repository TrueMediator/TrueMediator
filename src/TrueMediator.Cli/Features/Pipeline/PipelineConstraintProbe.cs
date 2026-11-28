using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed record PipelineConstraintProbe(string Key, INamedTypeSymbol Type, string Source);

using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record BehaviorRegistration(INamedTypeSymbol Type, bool Stream, SourceLocation? Location = null);

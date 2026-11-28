using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record AnalysisType(string? Project, INamedTypeSymbol Symbol, bool External);

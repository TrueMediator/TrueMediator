using TrueMediator.Cli.Common.Analysis;
using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Component(AnalysisProject Project, INamedTypeSymbol Type);

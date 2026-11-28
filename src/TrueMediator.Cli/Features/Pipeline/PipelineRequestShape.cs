using TrueMediator.Cli.Common.Analysis;
using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal sealed record PipelineRequestShape(AnalysisType Component, INamedTypeSymbol Request, ITypeSymbol Response,
    bool Stream, bool Void);

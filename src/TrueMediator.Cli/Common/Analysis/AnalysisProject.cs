using Microsoft.CodeAnalysis.CSharp;

namespace TrueMediator.Cli.Common.Analysis;

internal sealed record AnalysisProject(string Path, CSharpCompilation Compilation, string Framework, int FrameworkCount);

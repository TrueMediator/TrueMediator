namespace TrueMediator.Cli.Common.Analysis;

public sealed record AnalysisDiagnostic(string Id, FindingSeverity Severity, FindingConfidence Confidence,
    string Project, string Message, string Recommendation, SourceLocation? Location = null);

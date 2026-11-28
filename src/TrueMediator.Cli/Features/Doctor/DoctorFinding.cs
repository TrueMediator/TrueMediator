using TrueMediator.Cli.Common.Analysis;
namespace TrueMediator.Cli.Features.Doctor;

public sealed record DoctorFinding(string Id, FindingSeverity Severity, FindingConfidence Confidence,
    string Project, string Message, string Recommendation, SourceLocation? Location = null);

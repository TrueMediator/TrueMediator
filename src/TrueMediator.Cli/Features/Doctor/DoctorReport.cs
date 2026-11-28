using TrueMediator.Cli.Common.Analysis;
namespace TrueMediator.Cli.Features.Doctor;

public sealed record DoctorReport(string Target, bool Complete, int Projects, int Requests,
    int Handlers, int Notifications, int NotificationHandlers, int Behaviors,
    IReadOnlyList<AnalyzedProject> AnalyzedProjects, IReadOnlyList<DoctorFinding> Findings)
{
    public int Errors => Findings.Count(f => f.Severity == FindingSeverity.Error);
    public int Warnings => Findings.Count(f => f.Severity == FindingSeverity.Warning);
    public int Information => Findings.Count(f => f.Severity == FindingSeverity.Info);
    public string Health => !Complete ? "incomplete" : Errors > 0 ? "unhealthy" : Warnings > 0 ? "review" : "healthy";
}

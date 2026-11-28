using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Doctor;

public sealed class DoctorHandler : IRequestHandler<Doctor, CliResult>
{
    public async Task<CliResult> Handle(Doctor request, CancellationToken cancellationToken)
    {
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(request.Target,
            request.NotificationSeverity, cancellationToken, request.Framework);
        int exitCode = !report.Complete ? 2
            : report.Errors > 0 || (request.WarningsAsErrors && report.Warnings > 0) ? 1 : 0;
        return new CliResult(exitCode, DoctorReportFormatter.Format(report, request.Format), false);
    }
}

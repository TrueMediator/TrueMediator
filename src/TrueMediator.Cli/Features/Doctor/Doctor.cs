using TrueMediator.Contracts;
using TrueMediator.Cli.Common;

namespace TrueMediator.Cli.Features.Doctor;

public sealed record Doctor(string? Target, DoctorOutputFormat Format = DoctorOutputFormat.Text,
    bool WarningsAsErrors = false, NotificationSeverity NotificationSeverity = NotificationSeverity.Info,
    string? Framework = null) : IRequest<CliResult>;

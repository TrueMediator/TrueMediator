using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed class DoctorCommand : Command
{
    internal DoctorCommand(ISender sender, TargetOption target)
        : base("doctor", "Assess TrueMediator application health using offline static analysis.")
    {
        var format = new Option<DoctorOutputFormat>("--format") { Description = "Report format: text or json." };
        var warningsAsErrors = new Option<bool>("--warnings-as-errors") { Description = "Fail CI checks when warnings are found." };
        var framework = new Option<string?>("--framework") { Description = "Select the target framework for multi-target projects, for example net10.0." };
        var notificationSeverity = new Option<NotificationSeverity>("--notification-severity")
        {
            Description = "Severity for notifications without subscribers: info or warning."
        };
        Options.Add(format);
        Options.Add(warningsAsErrors);
        Options.Add(framework);
        Options.Add(notificationSeverity);

        MediatorCommandAction.Bind(this, sender, parseResult => new Doctor(parseResult.GetValue(target),
            parseResult.GetValue(format), parseResult.GetValue(warningsAsErrors),
            parseResult.GetValue(notificationSeverity), parseResult.GetValue(framework)));
    }
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrueMediator.Cli.Features.Doctor;

public static class DoctorReportFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Format(DoctorReport report, DoctorOutputFormat format)
    {
        if (format == DoctorOutputFormat.Json) return JsonSerializer.Serialize(report, JsonOptions);
        var text = new StringBuilder();
        text.AppendLine($"TrueMediator Doctor — {report.Health}");
        text.AppendLine($"Target: {report.Target}");
        text.AppendLine($"Projects: {report.Projects}; requests: {report.Requests}; handlers: {report.Handlers}; " +
            $"notifications: {report.Notifications}; subscribers: {report.NotificationHandlers}; behaviors: {report.Behaviors}");
        text.AppendLine($"Errors: {report.Errors}; warnings: {report.Warnings}; information: {report.Information}");
        text.AppendLine("Static analysis only. Runtime service resolution and dynamically constructed dispatches are not verified.");
        foreach (DoctorFinding finding in report.Findings)
        {
            text.AppendLine();
            text.AppendLine($"{finding.Severity.ToString().ToUpperInvariant()} {finding.Id} [{finding.Confidence.ToString().ToLowerInvariant()}] {finding.Message}");
            text.AppendLine($"  Project: {finding.Project}");
            if (finding.Location is { } location)
                text.AppendLine($"  {location.File}:{location.Line}:{location.Column}");
            text.AppendLine($"  Fix: {finding.Recommendation}");
        }
        return text.ToString().TrimEnd();
    }
}

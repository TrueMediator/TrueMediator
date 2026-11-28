namespace TrueMediator.Cli.Common;

public sealed record CliResult(int ExitCode, string Message, bool StandardError = true)
{
    public static CliResult NotImplemented(string command) => new(
        2,
        $"'{command}' is not implemented yet. This command currently provides scaffolding only.");
}

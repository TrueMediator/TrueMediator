using System.CommandLine;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Common;

internal static class MediatorCommandAction
{
    internal static void Bind(Command command, ISender sender, Func<ParseResult, IRequest<CliResult>> createRequest)
    {
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            CliResult result = await sender.Send(createRequest(parseResult), cancellationToken);
            await (result.StandardError ? Console.Error : Console.Out).WriteLineAsync(result.Message);
            return result.ExitCode;
        });
    }
}

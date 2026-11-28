namespace TrueMediator.Cli.Features.Explorer;

public sealed record ExplorerMessage(string RequestType, string? ResponseType, bool IsStream, bool ReturnsVoid);

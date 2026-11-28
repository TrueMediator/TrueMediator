using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineScopeInfo(string Id, string Project, string Framework,
    bool DiscoveryKnown, bool Valid, SourceLocation? Location);

using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed record PipelineBehaviorRegistrationInfo(string Scope, string Project, bool Configured,
    bool Registered, bool Valid, IReadOnlyList<SourceLocation> Locations, string Explanation);

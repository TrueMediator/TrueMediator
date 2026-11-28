using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal static class FindingLocations
{
    internal static SourceLocation? From(Location? location)
    {
        if (location is not { IsInSource: true }) return null;
        FileLinePositionSpan span = location.GetLineSpan();
        return new SourceLocation(span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
    }
}

using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Dispatch(Component? Owner, INamedTypeSymbol Message, Location Location);

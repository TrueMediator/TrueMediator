using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Request(Component Component, INamedTypeSymbol Contract);

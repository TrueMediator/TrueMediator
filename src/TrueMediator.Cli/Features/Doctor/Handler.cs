using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Handler(Component Component, INamedTypeSymbol Contract);

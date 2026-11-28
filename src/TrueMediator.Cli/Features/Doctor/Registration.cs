using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Registration(INamedTypeSymbol Service, INamedTypeSymbol Implementation, string Lifetime);

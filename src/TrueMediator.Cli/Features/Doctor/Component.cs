using Microsoft.CodeAnalysis;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record Component(DoctorProject Project, INamedTypeSymbol Type);

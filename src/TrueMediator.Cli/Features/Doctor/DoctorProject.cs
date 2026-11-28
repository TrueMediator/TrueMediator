using Microsoft.CodeAnalysis.CSharp;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed record DoctorProject(string Path, CSharpCompilation Compilation, string Framework, int FrameworkCount);

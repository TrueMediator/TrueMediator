using TrueMediator.Cli.Common.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Features.Doctor;

internal static class DoctorConstraintAnalyzer
{
    internal static void Analyze(AnalysisProject[] projects,
        (INamedTypeSymbol Type, INamedTypeSymbol Contract)[] requests,
        INamedTypeSymbol[] behaviors, HashSet<string> registered, List<DoctorFinding> findings, CancellationToken token)
    {
        string[] constraintIds = ["CS0310", "CS0311", "CS0314", "CS0315", "CS0452", "CS0453", "CS8377", "CS8714"];
        foreach (AnalysisProject project in projects)
        {
            token.ThrowIfCancellationRequested();
            if (!project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)).Any(t => t.GetRoot(token).DescendantNodes()
                .OfType<InvocationExpressionSyntax>().Any(c => DoctorAnalyzer.CallName(c) == "AddTrueMediator"))) continue;
            var probes = new List<(INamedTypeSymbol Behavior, INamedTypeSymbol Request, string Source)>();
            foreach (INamedTypeSymbol behavior in behaviors.Where(b => b.Arity == 2 && registered.Contains(DoctorAnalyzer.Key(b.OriginalDefinition))))
            {
                foreach ((INamedTypeSymbol request, INamedTypeSymbol contract) in requests)
                {
                    // Stream behaviors are checked against streams; request behaviors against ordinary requests.
                    bool stream = contract.Name == "IStreamRequest";
                    if (!behavior.AllInterfaces.Any(i => DoctorAnalyzer.IsContract(i, stream ? "IStreamPipelineBehavior" : "IPipelineBehavior"))) continue;
                    ITypeSymbol? response = contract.TypeArguments.Length > 0 ? contract.TypeArguments[0] : project.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.Unit");
                    if (response == null) continue;
                    string constructed = behavior.Construct(request, response).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    probes.Add((behavior, request, $"    private {constructed} field{probes.Count};"));
                }
            }
            if (probes.Count == 0) continue;
            CSharpParseOptions parse = (CSharpParseOptions)project.Compilation.SyntaxTrees.First().Options;
            var tree = CSharpSyntaxTree.ParseText("#nullable enable\ninternal class __TrueMediatorDoctorConstraintProbes {\n" +
                string.Join('\n', probes.Select(p => p.Source)) + "\n}", parse, cancellationToken: token);
            CSharpCompilation probe = project.Compilation.AddSyntaxTrees(tree);
            foreach (Diagnostic diagnostic in probe.GetDiagnostics(token).Where(d => d.Location.SourceTree == tree && constraintIds.Contains(d.Id)))
            {
                int line = diagnostic.Location.GetLineSpan().StartLinePosition.Line - 2;
                if (line < 0 || line >= probes.Count) continue;
                var item = probes[line];
                findings.Add(new DoctorFinding("TMD114", FindingSeverity.Info, FindingConfidence.Potential, project.Path,
                    $"Behavior '{item.Behavior.ToDisplayString()}' has constraints that exclude request '{item.Request.ToDisplayString()}': {diagnostic.GetMessage()}",
                    "Verify that this pipeline exclusion is intentional. Adjust the generic constraints or use a compatible behavior if this request should be covered.",
                    FindingLocations.From(item.Behavior.Locations.FirstOrDefault())));
            }
        }
    }
}

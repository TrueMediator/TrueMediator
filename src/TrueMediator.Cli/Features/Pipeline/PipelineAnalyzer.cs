using System.Text.Json;
using System.Xml;
using Microsoft.CodeAnalysis;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

public sealed class PipelineAnalyzer
{
    public async Task<PipelineReport> AnalyzeAsync(string? target, string? request = null, PipelineOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new PipelineOptions();
        request = request?.Trim();
        string? behaviorQuery = options.Behavior?.Trim();
        var diagnostics = new List<AnalysisDiagnostic>();
        var loader = new ProjectLoader(diagnostics.Add, options.Framework);
        string path;
        try
        {
            path = Path.GetFullPath(target ?? Directory.GetCurrentDirectory());
            await loader.LoadAsync(path, cancellationToken);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or XmlException or JsonException or ArgumentException)
        { path = target ?? Directory.GetCurrentDirectory(); loader.Incomplete(path, error.Message); }
        AnalysisProject[] projects = loader.Projects.ToArray();
        if (projects.Length > 0 && !projects.Any(p => p.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") != null))
            loader.Incomplete(path, "No usable TrueMediator.Contracts reference was found. Pipeline Inspector supports TrueMediator applications only.");
        foreach (AnalysisProject project in projects)
            if (project.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") is { } contract && contract.ContainingAssembly.Identity.Version.Major != 3)
                loader.Incomplete(project.Path, $"TrueMediator.Contracts {contract.ContainingAssembly.Identity.Version} is outside the supported 3.x diagnostic model.");
        RegistrationScope[] allScopes = RegistrationReader.Read(projects, diagnostics, cancellationToken);
        GeneratedDispatchModel[] allGenerated = allScopes.Select(s => GeneratedDispatchReader.Read(s, cancellationToken)).ToArray();
        AnalysisType[] catalog = TypeCatalog.Read(projects, allScopes, allGenerated, PipelineTypes.Relevant, cancellationToken);
        RegistrationScope[] scopes = allScopes.Where(s => string.IsNullOrWhiteSpace(options.Project) || s.Project.Path.Contains(options.Project, StringComparison.OrdinalIgnoreCase)).ToArray();
        GeneratedDispatchModel[] generated = allGenerated.Where(g => scopes.Any(s => s.Id == g.Scope)).ToArray();
        AnalysisType[] requestTypes = catalog.Where(c => PipelineTypes.Request(c.Symbol) && PipelineTypes.Namespace(c.Symbol, options.Namespace) &&
            (request != null || !c.Symbol.IsAbstract && !AnalysisSymbols.Open(c.Symbol))).ToArray();
        AnalysisType[] behaviorTypes = catalog.Where(c => PipelineTypes.Behavior(c.Symbol) && PipelineTypes.Namespace(c.Symbol, options.Namespace)).ToArray();
        AnalysisType[] selected = PipelineTypes.Select(requestTypes, request);
        AnalysisType[] selectedBehaviors = PipelineTypes.Select(behaviorTypes, behaviorQuery);
        bool projectMissing = !string.IsNullOrWhiteSpace(options.Project) && !projects.Any(p => p.Path.Contains(options.Project, StringComparison.OrdinalIgnoreCase));
        if (projectMissing)
        {
            selected = [];
            diagnostics.Add(new AnalysisDiagnostic("TMP005", FindingSeverity.Warning, FindingConfidence.Confirmed, path,
                $"No analyzed project matches '{options.Project}'.", "Use a project name or path from the target solution."));
        }
        PipelineSelection requestSelection = projectMissing ? PipelineSelection.NotFound : PipelineTypes.Selection(request, selected.Length);
        PipelineSelection behaviorSelection = PipelineTypes.Selection(behaviorQuery, selectedBehaviors.Length);
        var shapes = new List<PipelineRequestShape>();
        foreach (AnalysisType component in selected)
            foreach (INamedTypeSymbol contract in AnalysisSymbols.MessageContracts(component.Symbol))
            {
                ITypeSymbol? response = contract.TypeArguments.Length > 0 ? contract.TypeArguments[0] : projects.Select(p => p.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.Unit")).FirstOrDefault(t => t != null);
                if (response != null) shapes.Add(new PipelineRequestShape(component, component.Symbol, response, contract.Name == "IStreamRequest", contract.TypeArguments.Length == 0));
            }
        var evaluators = scopes.ToDictionary(s => s.Id, s => new PipelineConstraintEvaluator(s, shapes.ToArray(), cancellationToken), StringComparer.Ordinal);
        var builder = new PipelineInspectionBuilder(catalog, selectedBehaviors, diagnostics);
        var inspections = new List<PipelineInspection>();
        if (behaviorQuery == null || behaviorSelection == PipelineSelection.Single)
            foreach (PipelineRequestShape shape in shapes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RegistrationScope[] relevant = scopes.Where(scope => !string.IsNullOrWhiteSpace(options.Project) ||
                    scope.Assemblies.Any(a => a.Identity.Equals(shape.Request.ContainingAssembly.Identity)) ||
                    generated.First(g => g.Scope == scope.Id).Pipelines.Any(p => AnalysisSymbols.Key(p.Request) == AnalysisSymbols.Key(shape.Request)) ||
                    catalog.Any(c => scope.Assemblies.Any(a => a.Identity.Equals(c.Symbol.ContainingAssembly.Identity)) && c.Symbol.AllInterfaces.Any(i =>
                        (AnalysisSymbols.Contract(i, "IRequestHandler") || AnalysisSymbols.Contract(i, "IStreamRequestHandler")) && AnalysisSymbols.Key(i.TypeArguments[0]) == AnalysisSymbols.Key(shape.Request)))).ToArray();
                if (relevant.Length == 0) inspections.Add(builder.Build(shape, null, null, null, cancellationToken));
                else foreach (RegistrationScope scope in relevant)
                    inspections.Add(builder.Build(shape, scope, generated.First(g => g.Scope == scope.Id), evaluators[scope.Id], cancellationToken));
            }
        var details = new List<PipelineBehaviorDetail>();
        foreach (AnalysisType behavior in selectedBehaviors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool regular = behavior.Symbol.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "IPipelineBehavior"));
            bool stream = behavior.Symbol.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "IStreamPipelineBehavior"));
            PipelineBehaviorFlow flow = PipelineBehaviorFlowAnalyzer.Analyze(behavior.Symbol, projects, !regular, cancellationToken);
            PipelineBehaviorFlow? streamFlow = regular && stream ? PipelineBehaviorFlowAnalyzer.Analyze(behavior.Symbol, projects, true, cancellationToken) : null;
            var registrations = scopes.Select(scope =>
            {
                BehaviorRegistration[] entries = scope.Behaviors.Where(b => AnalysisSymbols.Key(b.Type.OriginalDefinition) == AnalysisSymbols.Key(behavior.Symbol.OriginalDefinition)).ToArray();
                bool registered = generated.First(g => g.Scope == scope.Id).RegisteredTypes.Contains(AnalysisSymbols.Key(behavior.Symbol.OriginalDefinition));
                return new PipelineBehaviorRegistrationInfo(scope.Id, scope.Project.Path, entries.Length > 0, registered, scope.Valid,
                    entries.Select(e => e.Location).OfType<SourceLocation>().Distinct().ToArray(), !scope.Valid ? "This composition root is incomplete or has generator errors."
                        : registered ? "Present in generated DI registration; runtime execution is not verified." : entries.Length > 0 ? "Configured, but may not have any applicable request closures." : "No explicit registration in this composition root; automatic integration behavior may be added per request.");
            }).ToArray();
            PipelineDependency[] dependencies = behavior.Symbol.InstanceConstructors.Where(c => c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
                .OrderBy(c => c.ToDisplayString(), StringComparer.Ordinal).SelectMany(c => c.Parameters).Select(p => new PipelineDependency(AnalysisSymbols.Display(p.Type), p.Name,
                    p.HasExplicitDefaultValue, FindingLocations.From(p.Locations.FirstOrDefault()))).ToArray();
            details.Add(new PipelineBehaviorDetail(PipelineTypes.Candidate(behavior), behavior.Symbol.AllInterfaces.Where(i => AnalysisSymbols.Contract(i, "IPipelineBehavior") || AnalysisSymbols.Contract(i, "IStreamPipelineBehavior"))
                .Select(AnalysisSymbols.Display).Order(StringComparer.Ordinal).ToArray(), PipelineTypes.Constraints(behavior.Symbol), dependencies, flow, registrations, streamFlow));
        }
        return new PipelineReport(path, loader.Complete, request, behaviorQuery, requestSelection, behaviorSelection,
            selected.Select(PipelineTypes.Candidate).ToArray(), selectedBehaviors.Select(PipelineTypes.Candidate).ToArray(),
            scopes.Select(s => new PipelineScopeInfo(s.Id, s.Project.Path, s.Project.Framework, s.DiscoveryKnown, s.Valid, s.Location)).ToArray(), inspections, details,
            diagnostics.Select(d => !loader.Complete && d.Severity == FindingSeverity.Error ? d with { Confidence = FindingConfidence.Potential } : d).Distinct()
                .OrderByDescending(d => d.Severity).ThenBy(d => d.Project, StringComparer.Ordinal).ThenBy(d => d.Location?.File, StringComparer.Ordinal)
                .ThenBy(d => d.Location?.Line).ThenBy(d => d.Location?.Column).ThenBy(d => d.Id, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray());
    }
}

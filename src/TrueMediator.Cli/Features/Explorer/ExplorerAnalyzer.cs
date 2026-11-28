using System.Text.Json;
using System.Xml;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

public sealed class ExplorerAnalyzer
{
    public async Task<ExplorerReport> AnalyzeAsync(string? target, ExplorerOptions? options = null,
        ExplorerView view = ExplorerView.List, string? query = null, CancellationToken cancellationToken = default)
    {
        options ??= new ExplorerOptions();
        query = query?.Trim();
        var diagnostics = new List<AnalysisDiagnostic>();
        var loader = new ProjectLoader(diagnostics.Add, options.Framework);
        string path;
        try
        {
            path = Path.GetFullPath(target ?? Directory.GetCurrentDirectory());
            await loader.LoadAsync(path, cancellationToken);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or XmlException or JsonException or ArgumentException)
        {
            path = target ?? Directory.GetCurrentDirectory();
            loader.Incomplete(path, error.Message);
        }
        AnalysisProject[] projects = loader.Projects.ToArray();
        if (projects.Length > 0 && !projects.Any(p => p.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") != null))
            loader.Incomplete(path, "No usable TrueMediator.Contracts reference was found. Explorer supports TrueMediator applications only.");
        foreach (AnalysisProject project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (project.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") is { } contract && contract.ContainingAssembly.Identity.Version.Major != 3)
                loader.Incomplete(project.Path, $"TrueMediator.Contracts {contract.ContainingAssembly.Identity.Version} is outside the supported 3.x diagnostic model.");
        }
        RegistrationScope[] scopes = RegistrationReader.Read(projects, diagnostics, cancellationToken);
        GeneratedDispatchModel[] generated = scopes.Select(s => GeneratedDispatchReader.Read(s, cancellationToken)).ToArray();
        AnalysisType[] catalog = TypeCatalog.Read(projects, scopes, generated, type => ExplorerSymbols.Kinds(type).Length > 0, cancellationToken);
        ExplorerInvocation[] calls = ExplorerCallReader.Read(projects, cancellationToken);
        var builder = new ExplorerComponentBuilder(catalog, scopes, generated, calls);
        ExplorerComponent[] components = catalog.Select(e => builder.Build(e, cancellationToken)).ToArray();
        IEnumerable<ExplorerComponent> filtered = components.Where(c =>
            (string.IsNullOrWhiteSpace(options.Project) || c.Project?.Contains(options.Project, StringComparison.OrdinalIgnoreCase) == true) &&
            (string.IsNullOrWhiteSpace(options.Namespace) || c.Namespace.Equals(options.Namespace.TrimEnd('.'), StringComparison.OrdinalIgnoreCase) ||
                c.Namespace.StartsWith(options.Namespace.TrimEnd('.') + ".", StringComparison.OrdinalIgnoreCase)) &&
            (options.Type == null || c.Kinds.Contains(options.Type.Value)));
        if (!string.IsNullOrEmpty(query))
        {
            ExplorerComponent[] candidates = filtered.ToArray();
            ExplorerComponent[] exact = view == ExplorerView.Inspect ? candidates.Where(c =>
                c.Id.Equals(query, StringComparison.OrdinalIgnoreCase) || c.FullName.Equals(query, StringComparison.OrdinalIgnoreCase) || c.Name.Equals(query, StringComparison.OrdinalIgnoreCase)).ToArray() : [];
            filtered = exact.Length > 0 ? exact : candidates.Where(c => c.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) || c.Id.Equals(query, StringComparison.OrdinalIgnoreCase));
        }
        ExplorerComponent[] matches = filtered.ToArray();
        ExplorerSelection selection = query == null ? ExplorerSelection.All : matches.Length == 0 ? ExplorerSelection.NotFound
            : matches.Length == 1 ? ExplorerSelection.Single : view == ExplorerView.Inspect ? ExplorerSelection.Ambiguous : ExplorerSelection.Matches;
        AnalysisDiagnostic[] ordered = diagnostics.Select(d => !loader.Complete && d.Severity == FindingSeverity.Error ? d with { Confidence = FindingConfidence.Potential } : d)
            .Distinct().OrderByDescending(d => d.Severity).ThenBy(d => d.Project, StringComparer.Ordinal)
            .ThenBy(d => d.Location?.File, StringComparer.Ordinal).ThenBy(d => d.Location?.Line).ThenBy(d => d.Location?.Column)
            .ThenBy(d => d.Id, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray();
        return new ExplorerReport(path, loader.Complete, components.Length, view, query, selection,
            projects.Select(p => new ExplorerProject(p.Path, p.Compilation.AssemblyName!, p.Framework)).ToArray(), matches, calls.Select(c => c.Site).ToArray(), ordered);
    }
}

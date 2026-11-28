using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Common.Analysis;

// Deliberately does not use MSBuildWorkspace: evaluating user build targets can execute code.
internal sealed class ProjectLoader(Action<AnalysisDiagnostic> onDiagnostic, string? requestedFramework = null)
{
    private readonly List<AnalysisDiagnostic> findings = [];
    private readonly Dictionary<string, AnalysisProject> projects = new(StringComparer.Ordinal);
    private readonly HashSet<string> loading = new(StringComparer.Ordinal);
    internal bool Complete { get; private set; } = true;
    internal IReadOnlyList<AnalysisProject> Projects => projects.Values.OrderBy(p => p.Path, StringComparer.Ordinal).ToArray();

    internal async Task LoadAsync(string target, CancellationToken token)
    {
        foreach (string project in Discover(target)) await LoadProjectAsync(project, token);
    }

    private IEnumerable<string> Discover(string target)
    {
        if (Directory.Exists(target))
        {
            var directory = new DirectoryInfo(target);
            while (directory != null)
            {
                string[] solutions = Directory.GetFiles(directory.FullName, "*.sln*")
                    .Where(p => Path.GetExtension(p) is ".sln" or ".slnx").Order(StringComparer.Ordinal).ToArray();
                string[] candidates = solutions.Length > 0 ? solutions : Directory.GetFiles(directory.FullName, "*.csproj").Order(StringComparer.Ordinal).ToArray();
                if (candidates.Length > 1) throw new InvalidDataException("Multiple targets found. Select one explicitly with --target.");
                if (candidates.Length == 1) return Discover(candidates[0]);
                directory = directory.Parent;
            }
            throw new FileNotFoundException("No C# project or solution found. Pass --target with a project or solution path.");
        }
        if (!File.Exists(target)) throw new FileNotFoundException($"Target does not exist: {target}");
        string folder = Path.GetDirectoryName(target)!;
        switch (Path.GetExtension(target).ToLowerInvariant())
        {
            case ".csproj": return [target];
            case ".slnx":
                string[] paths = ReadXml(target).Descendants("Project").Select(e => (string?)e.Attribute("Path"))
                    .OfType<string>().ToArray();
                if (paths.Any(p => Path.GetExtension(p).EndsWith("proj", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
                    Incomplete(target, "The solution contains non-C# projects.");
                return ValidateSolutionProjects(paths.Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)), folder);
            case ".sln":
                string content = File.ReadAllText(target);
                var entries = Regex.Matches(content, "Project\\([^\\r\\n]+?=\\s*\"[^\"]*\",\\s*\"([^\"]+\\.[^\"]*proj)\"")
                    .Select(m => m.Groups[1].Value).ToArray();
                if (entries.Any(p => !p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))) Incomplete(target, "The solution contains non-C# projects.");
                return ValidateSolutionProjects(entries.Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)), folder);
            default: throw new InvalidDataException("Supported targets are C# .csproj projects, .sln/.slnx solutions, and directories.");
        }
    }

    private static string[] ValidateSolutionProjects(IEnumerable<string> paths, string folder)
    {
        string[] result = paths.Select(p => Resolve(folder, p)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return result.Length > 0 ? result : throw new InvalidDataException("The solution contains no C# projects.");
    }

    private async Task<AnalysisProject?> LoadProjectAsync(string path, CancellationToken token, string? consumingFramework = null)
    {
        token.ThrowIfCancellationRequested();
        if (projects.TryGetValue(path, out AnalysisProject? cached))
        {
            if (consumingFramework == null && requestedFramework == null && cached.FrameworkCount > 1)
                Incomplete(path, $"Only {cached.Framework} is analyzed; select --framework to explicitly scope the analysis.");
            return cached;
        }
        if (!loading.Add(path)) { Incomplete(path, "Circular project references prevent complete analysis."); return null; }
        try
        {
            XDocument document = ReadXml(path);
            string folder = Path.GetDirectoryName(path)!;
            var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string? props = FindAncestorFile(folder, "Directory.Build.props");
            if (props != null) ReadProperties(ReadXml(props), properties);
            ReadProperties(document, properties);
            string Get(string name, string fallback = "") => properties.GetValueOrDefault(name, fallback);
            string[] frameworks = (string.IsNullOrWhiteSpace(Get("TargetFramework")) ? Get("TargetFrameworks", "net10.0") : Get("TargetFramework")).Split(';', StringSplitOptions.RemoveEmptyEntries);
            string? preferred = requestedFramework ?? consumingFramework;
            string framework = frameworks.FirstOrDefault(f => f == preferred) ?? frameworks.FirstOrDefault(f => f == "net10.0") ?? frameworks.FirstOrDefault() ?? "net10.0";
            if (framework.Contains('-')) Incomplete(path, "Platform-specific framework symbols and targeting settings are not fully modeled.");
            if (requestedFramework != null && consumingFramework == null && !frameworks.Contains(requestedFramework))
                Incomplete(path, $"Requested framework '{requestedFramework}' is not declared by this project.");
            if (frameworks.Length > 1 && preferred == null)
                Incomplete(path, $"Only {framework} is analyzed; select --framework to explicitly scope the analysis.");
            if (document.Descendants().Any(e => e.Name.LocalName is "Import" or "Target") ||
                (props != null && ReadXml(props).Descendants().Any(e => e.Name.LocalName is "Import" or "Target")) ||
                FindAncestorFile(folder, "Directory.Build.targets") != null)
                Incomplete(path, "Custom imports or build targets are not executed; they may alter sources, references, or registrations.");
            string[] evaluatedNames = ["Compile", "ProjectReference", "Reference", "DefineConstants", "ImplicitUsings", "EnableDefaultCompileItems", "TargetFramework", "TargetFrameworks"];
            if (new[] { document, props == null ? null : ReadXml(props) }.OfType<XDocument>().SelectMany(d => d.Descendants()).Any(e => evaluatedNames.Contains(e.Name.LocalName) &&
                (e.AncestorsAndSelf().Any(a => a.Attribute("Condition") != null) || e.Value.Contains("$(", StringComparison.Ordinal))))
                Incomplete(path, "Conditional or computed project inputs cannot be fully evaluated without MSBuild.");
            if ((props != null && ReadXml(props).Descendants().Any(e => e.Name.LocalName is "Compile" or "Reference" or "ProjectReference" or "Using")) ||
                document.Descendants().Any(e => e.Name.LocalName is "EnableDefaultItems" or "DefaultItemExcludes" or "DefaultItemExcludesInProjectFolder" or "BaseIntermediateOutputPath" or "IntermediateOutputPath" or "Using" ||
                    e.Name.LocalName == "Compile" && e.Attribute("Exclude") != null))
                Incomplete(path, "Custom inherited items, global usings, or default item/output settings are not fully modeled.");

            // The root restore graph resolves package versions; dependency projects may carry older graphs.
            var references = PackageReferences(path, framework).ToList();
            references.AddRange(FrameworkReferences(path, framework));
            foreach (XElement reference in document.Descendants().Where(e => e.Name.LocalName == "Reference"))
            {
                string? hint = reference.Elements().FirstOrDefault(e => e.Name.LocalName == "HintPath")?.Value;
                if (hint != null && !hint.Contains("$(", StringComparison.Ordinal)) AddReference(Resolve(folder, hint));
                else Incomplete(path, "An assembly reference has no statically resolvable HintPath.");
            }
            foreach (XElement reference in document.Descendants().Where(e => e.Name.LocalName == "ProjectReference"))
            {
                if (reference.Attribute("ReferenceOutputAssembly")?.Value == "false" ||
                    reference.Elements().Any(e => e.Name.LocalName == "ReferenceOutputAssembly" && e.Value == "false") ||
                    reference.Attribute("OutputItemType")?.Value == "Analyzer") continue;
                string? include = (string?)reference.Attribute("Include");
                if (include == null || include.Contains("$(", StringComparison.Ordinal)) { Incomplete(path, "A project reference cannot be resolved statically."); continue; }
                AnalysisProject? dependency = await LoadProjectAsync(Resolve(folder, include), token, framework);
                if (dependency != null)
                {
                    references.AddRange(dependency.Compilation.References);
                    references.Add(dependency.Compilation.ToMetadataReference());
                }
            }
            var parseOptions = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: Symbols(framework, Get("DefineConstants")));
            var sources = new List<SyntaxTree>();
            var files = Get("EnableDefaultCompileItems").Equals("false", StringComparison.OrdinalIgnoreCase) ? new HashSet<string>(StringComparer.Ordinal)
                : EnumerateSources(folder).ToHashSet(StringComparer.Ordinal);
            foreach (XElement compile in document.Descendants().Where(e => e.Name.LocalName == "Compile"))
            {
                foreach (string action in new[] { "Include", "Remove" })
                {
                    if (compile.Attribute(action) is not { } attribute) continue;
                    foreach (string pattern in attribute.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (pattern.Contains("$(", StringComparison.Ordinal) || pattern.Contains('*') || pattern.Contains('?'))
                        { Incomplete(path, $"Compile {action} pattern '{pattern}' is not evaluated."); continue; }
                        string source = Resolve(folder, pattern);
                        if (action == "Remove") files.Remove(source); else files.Add(source);
                    }
                }
            }
            foreach (string file in files.Order(StringComparer.Ordinal))
                sources.Add(CSharpSyntaxTree.ParseText(await File.ReadAllTextAsync(file, token), parseOptions, file, cancellationToken: token));
            if (Get("ImplicitUsings").Equals("enable", StringComparison.OrdinalIgnoreCase) || Get("ImplicitUsings") == "true")
            {
                string usings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;";
                if (document.Root?.Attribute("Sdk")?.Value.Contains("Web", StringComparison.Ordinal) == true)
                    usings += "global using Microsoft.AspNetCore.Builder; global using Microsoft.AspNetCore.Hosting; global using Microsoft.AspNetCore.Http; global using Microsoft.AspNetCore.Routing; global using Microsoft.Extensions.Configuration; global using Microsoft.Extensions.DependencyInjection; global using Microsoft.Extensions.Hosting; global using Microsoft.Extensions.Logging;";
                sources.Add(CSharpSyntaxTree.ParseText(usings, parseOptions));
            }
            string assemblyVersion = Get("AssemblyVersion", Get("Version", Get("VersionPrefix", "1.0.0"))).Split('-')[0];
            if (Version.TryParse(assemblyVersion, out Version? parsedVersion) &&
                !sources.Any(t => t.GetRoot(token).DescendantNodes().OfType<AttributeListSyntax>().Any(a =>
                    a.Target?.Identifier.ValueText == "assembly" && a.Attributes.Any(attribute => attribute.Name.ToString().EndsWith("AssemblyVersion", StringComparison.Ordinal) ||
                        attribute.Name.ToString().EndsWith("AssemblyVersionAttribute", StringComparison.Ordinal)))))
                sources.Add(CSharpSyntaxTree.ParseText($"[assembly: System.Reflection.AssemblyVersion(\"{parsedVersion}\")]", parseOptions));
            var compilation = CSharpCompilation.Create(Get("AssemblyName", Path.GetFileNameWithoutExtension(path)), sources,
                references.DistinctBy(ReferenceName), new CSharpCompilationOptions(Get("OutputType").Equals("Exe", StringComparison.OrdinalIgnoreCase) ||
                    document.Root?.Attribute("Sdk")?.Value.Contains("Web", StringComparison.Ordinal) == true ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
                    allowUnsafe: Get("AllowUnsafeBlocks") == "true", nullableContextOptions:
                    Enum.TryParse(Get("Nullable", "disable"), true, out NullableContextOptions nullable) ? nullable : NullableContextOptions.Disable));
            // Run only the CLI's bundled generator, never arbitrary analyzers from the target.
            if (compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") != null)
            {
                GeneratorDriver driver = CSharpGeneratorDriver.Create([new TrueMediator.SourceGenerator.TrueMediatorGenerator().AsSourceGenerator()], parseOptions: parseOptions);
                driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation generated, out var diagnostics, token);
                compilation = (CSharpCompilation)generated;
                foreach (Diagnostic diagnostic in diagnostics)
                {
                    if (!diagnostic.Id.StartsWith("TM", StringComparison.Ordinal)) { Incomplete(path, diagnostic.GetMessage()); continue; }
                    AddDiagnostic(new AnalysisDiagnostic(diagnostic.Id, diagnostic.Severity == DiagnosticSeverity.Error ? FindingSeverity.Error : FindingSeverity.Warning,
                        FindingConfidence.Confirmed, path, diagnostic.GetMessage(), "Correct the component or AddTrueMediator configuration described by this TrueMediator diagnostic.", FindingLocations.From(diagnostic.Location)));
                }
            }
            bool generatorFailed = findings.Any(f => f.Project == path && f.Id.StartsWith("TM", StringComparison.Ordinal) && int.TryParse(f.Id.AsSpan(2), out _));
            var errors = compilation.GetDiagnostics(token).Where(d => d.Severity == DiagnosticSeverity.Error &&
                !(generatorFailed && d.Id == "CS1061" && d.GetMessage().Contains("AddTrueMediator", StringComparison.Ordinal))).ToArray();
            if (errors.Length > 0)
            {
                Incomplete(path, $"Source compilation has {errors.Length} error(s); semantic relationships may be unresolved. No target code or third-party generators were executed.");
                foreach (Diagnostic error in errors.Take(20))
                    AddDiagnostic(new AnalysisDiagnostic(error.Id, FindingSeverity.Warning, FindingConfidence.Potential, path, error.GetMessage(),
                        "Resolve the compilation error, restore dependencies separately if needed, or account for generated/custom build inputs before relying on this report.", FindingLocations.From(error.Location)));
            }
            var project = new AnalysisProject(path, compilation, framework, frameworks.Length);
            projects.Add(path, project);
            return project;

            void AddReference(string file)
            {
                if (File.Exists(file)) references.Add(MetadataReference.CreateFromFile(file));
                else Incomplete(path, $"Reference file is missing: {file}");
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or XmlException or JsonException or BadImageFormatException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            Incomplete(path, $"Project could not be loaded: {error.Message}");
            return null;
        }
        finally { loading.Remove(path); }
    }

    private IEnumerable<MetadataReference> FrameworkReferences(string project, string framework)
    {
        Match tfm = Regex.Match(framework, @"^net(?<version>\d+\.\d+)(?:-|$)");
        string version = tfm.Success ? tfm.Groups["version"].Value : "";
        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string[] roots = [Path.GetFullPath(Path.Combine(runtime, "../../..")), Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? "",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet"), "/usr/lib/dotnet", "/usr/share/dotnet"];
        var names = new HashSet<string>(StringComparer.Ordinal) { "Microsoft.NETCore.App.Ref" };
        XDocument document = ReadXml(project);
        if (document.Root?.Attribute("Sdk")?.Value.Contains("Web", StringComparison.Ordinal) == true) names.Add("Microsoft.AspNetCore.App.Ref");
        foreach (XElement item in document.Descendants().Where(e => e.Name.LocalName == "FrameworkReference"))
            if (item.Attribute("Include")?.Value is { } name) names.Add(name + ".Ref");
        var paths = new List<string>();
        foreach (string name in names)
        {
            string? referenceFolder = roots.Where(Directory.Exists).Select(r => Path.Combine(r, "packs", name))
                .Where(Directory.Exists).SelectMany(p => Directory.GetDirectories(p))
                .Where(p => version.Length > 0 && Path.GetFileName(p).StartsWith(version + ".", StringComparison.Ordinal))
                .OrderByDescending(p => Version.TryParse(Path.GetFileName(p), out Version? v) ? v : new Version())
                .Select(p => Path.Combine(p, "ref", "net" + version)).FirstOrDefault(Directory.Exists);
            if (referenceFolder != null) paths.AddRange(Directory.GetFiles(referenceFolder, "*.dll"));
            else
            {
                Incomplete(project, $"Reference pack {name} for {framework} is unavailable; runtime references are a fallback.");
                paths.AddRange(Directory.GetFiles(runtime, "*.dll"));
            }
        }
        return paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p => MetadataReference.CreateFromFile(p));
    }

    private IEnumerable<MetadataReference> PackageReferences(string project, string framework)
    {
        string assets = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
        bool needsAssets = ReadXml(project).Descendants().Any(e => e.Name.LocalName == "PackageReference");
        if (!File.Exists(assets))
        {
            if (needsAssets) Incomplete(project, "Restored dependency metadata (obj/project.assets.json) is missing. Restore the target separately; the CLI never restores or builds it.");
            return [];
        }
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(assets));
        JsonElement root = json.RootElement;
        if (!root.GetProperty("targets").TryGetProperty(framework, out JsonElement target))
        { Incomplete(project, $"Restored dependencies for {framework} are unavailable."); return []; }
        string[] folders = root.GetProperty("packageFolders").EnumerateObject().Select(p => p.Name).ToArray();
        var references = new List<MetadataReference>();
        foreach (JsonProperty library in target.EnumerateObject())
        {
            if (!library.Value.TryGetProperty("type", out JsonElement kind) || kind.GetString() != "package" || !library.Value.TryGetProperty("compile", out JsonElement compile)) continue;
            if (!root.GetProperty("libraries").TryGetProperty(library.Name, out JsonElement metadata) || !metadata.TryGetProperty("path", out JsonElement packagePath)) continue;
            foreach (JsonProperty asset in compile.EnumerateObject().Where(p => p.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                string? file = folders.Select(f => Path.Combine(f, packagePath.GetString()!, asset.Name)).FirstOrDefault(File.Exists);
                if (file != null) references.Add(MetadataReference.CreateFromFile(file));
                else Incomplete(project, $"Restored compile reference is missing: {library.Name}/{asset.Name}");
            }
        }
        return references;
    }

    internal void Incomplete(string project, string message)
    {
        Complete = false;
        AddDiagnostic(new AnalysisDiagnostic("TMA000", FindingSeverity.Warning, FindingConfidence.Confirmed, project, message,
            "Review the limitation and supply a supported SDK-style C# project with restored dependencies. Analyze each target framework/configuration separately when necessary."));
    }

    private static IEnumerable<string> Symbols(string framework, string configured)
    {
        var symbols = configured.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(s => SyntaxFacts.IsValidIdentifier(s)).ToHashSet(StringComparer.Ordinal);
        symbols.Add("TRACE"); symbols.Add("DEBUG");
        symbols.Add(framework.Replace('.', '_').Replace('-', '_').ToUpperInvariant());
        Match match = Regex.Match(framework, @"^net(\d+)\.(\d+)");
        if (match.Success && int.TryParse(match.Groups[1].Value, out int major))
        {
            symbols.Add("NET"); symbols.Add("NETCOREAPP");
            symbols.Add($"NET{major}_{match.Groups[2].Value}");
            foreach (string previous in new[] { "1_0", "1_1", "2_0", "2_1", "2_2", "3_0", "3_1" })
                symbols.Add($"NETCOREAPP{previous}_OR_GREATER");
            for (int i = 5; i <= major; i++) symbols.Add($"NET{i}_0_OR_GREATER");
        }
        return symbols;
    }

    private static IEnumerable<string> EnumerateSources(string folder)
    {
        foreach (string file in Directory.GetFiles(folder, "*.cs")) yield return file;
        foreach (string child in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(child) is "bin" or "obj" or ".git" or ".vs" or ".idea" or "node_modules" or "artifacts" ||
                (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue;
            foreach (string file in EnumerateSources(child)) yield return file;
        }
    }

    private static void ReadProperties(XDocument document, Dictionary<string, string> properties)
    {
        foreach (XElement property in document.Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup"))
        {
            if (property.AncestorsAndSelf().Any(e => e.Attribute("Condition") != null)) continue;
            string value = property.Value;
            foreach ((string name, string replacement) in properties) value = value.Replace("$(" + name + ")", replacement, StringComparison.OrdinalIgnoreCase);
            properties[property.Name.LocalName] = value;
        }
    }

    private static string? FindAncestorFile(string folder, string name)
    {
        for (DirectoryInfo? directory = new(folder); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, name))) return Path.Combine(directory.FullName, name);
        return null;
    }

    private static XDocument ReadXml(string file)
    {
        using XmlReader reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }

    private void AddDiagnostic(AnalysisDiagnostic diagnostic)
    {
        findings.Add(diagnostic);
        onDiagnostic(diagnostic);
    }

    private static string Resolve(string folder, string path) => Path.GetFullPath(Path.Combine(folder, path.Replace('\\', Path.DirectorySeparatorChar)));

    private static string? ReferenceName(MetadataReference reference)
    {
        if (reference is CompilationReference compilation) return compilation.Compilation.AssemblyName;
        if (reference is PortableExecutableReference portable && portable.GetMetadata() is AssemblyMetadata assembly)
        {
            var metadata = assembly.GetModules()[0].GetMetadataReader();
            return metadata.GetString(metadata.GetAssemblyDefinition().Name);
        }
        return reference.Display;
    }
}

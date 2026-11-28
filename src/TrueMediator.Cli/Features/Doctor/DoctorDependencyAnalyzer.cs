using TrueMediator.Cli.Common.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Features.Doctor;

internal sealed class DoctorDependencyAnalyzer(List<DoctorFinding> findings)
{
    internal void Analyze(AnalysisProject[] projects, (string Path, INamedTypeSymbol Type)[] components, CancellationToken token)
    {
        var registrations = new Dictionary<string, List<Registration>>(StringComparer.Ordinal);
        var frameworkServices = new HashSet<string>(StringComparer.Ordinal);
        foreach (AnalysisProject project in projects)
        {
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                token.ThrowIfCancellationRequested();
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (InvocationExpressionSyntax call in tree.GetRoot(token).DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (!DoctorAnalyzer.IsServiceCollectionCall(call, model)) continue;
                    string name = DoctorAnalyzer.CallName(call);
                    if (name is "AddLogging" or "AddOptions" or "AddHttpClient" or "AddConfiguration") frameworkServices.Add(name);
                    if (name is "AddDbContext" or "AddDbContextPool" or "AddDbContextFactory")
                    {
                        if (call.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax genericContext } &&
                            genericContext.TypeArgumentList.Arguments.FirstOrDefault() is { } syntax && model.GetTypeInfo(syntax, token).Type is INamedTypeSymbol context)
                        {
                            Register(context, context, "Scoped");
                            if (project.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbContextOptions`1") is { } options)
                            {
                                INamedTypeSymbol closed = options.Construct(context);
                                Register(closed, closed, "Scoped");
                            }
                            if (project.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbContextOptions") is { } baseOptions)
                                Register(baseOptions, baseOptions, "Scoped");
                            if (name == "AddDbContextFactory" && project.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.IDbContextFactory`1") is { } factory)
                            {
                                INamedTypeSymbol closed = factory.Construct(context);
                                Register(closed, closed, "Singleton");
                            }
                        }
                    }
                    if (name is not ("AddScoped" or "AddTransient" or "AddSingleton" or "TryAddScoped" or "TryAddTransient" or "TryAddSingleton")) continue;
                    string lifetime = name.Contains("Singleton", StringComparison.Ordinal) ? "Singleton" : name.Contains("Scoped", StringComparison.Ordinal) ? "Scoped" : "Transient";
                    var types = new List<INamedTypeSymbol>();
                    if (call.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax generic })
                        types.AddRange(generic.TypeArgumentList.Arguments.Select(a => model.GetTypeInfo(a, token).Type).OfType<INamedTypeSymbol>());
                    else
                        types.AddRange(call.ArgumentList.Arguments.Select(a => a.Expression).OfType<TypeOfExpressionSyntax>()
                            .Select(t => model.GetTypeInfo(t.Type, token).Type).OfType<INamedTypeSymbol>());
                    if (types.Count == 0) continue;
                    INamedTypeSymbol service = types[0];
                    INamedTypeSymbol implementation = types.Count > 1 ? types[1] : service;
                    Register(service, implementation, lifetime);
                }
            }
        }
        foreach ((string path, INamedTypeSymbol component) in components)
        {
            token.ThrowIfCancellationRequested();
            var active = new HashSet<string>(StringComparer.Ordinal);
            Visit(component, [component.ToDisplayString()], false, 0);
            void Visit(INamedTypeSymbol type, List<string> chain, bool singleton, int depth)
            {
                token.ThrowIfCancellationRequested();
                if (depth > 64 || !active.Add(DoctorAnalyzer.Key(type)))
                {
                    Add("TMD113", $"Potential dependency cycle or excessive dependency depth: {string.Join(" -> ", chain)}.",
                        "Break circular constructor dependencies or register a factory for deferred resolution.", type.Locations.FirstOrDefault());
                    return;
                }
                IMethodSymbol[] constructors = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToArray();
                if (constructors.Length == 0) { active.Remove(DoctorAnalyzer.Key(type)); return; }
                // Microsoft DI can choose a constructor based on services available at runtime.
                IMethodSymbol constructor = constructors.OrderByDescending(c => c.Parameters.Length).ThenBy(c => c.ToDisplayString(), StringComparer.Ordinal).First();
                foreach (IParameterSymbol parameter in constructor.Parameters)
                {
                    if (parameter.HasExplicitDefaultValue || parameter.Type is not INamedTypeSymbol dependency || dependency.TypeKind == TypeKind.TypeParameter) continue;
                    string display = dependency.ToDisplayString();
                    if (BuiltIn(dependency)) continue;
                    List<Registration>? matches = Find(dependency);
                    List<string> dependencyChain = [.. chain, display];
                    if (matches == null)
                    {
                        Add("TMD110", $"Potentially unregistered dependency: {string.Join(" -> ", dependencyChain)}.",
                            "Register this dependency in the application container, or verify factory, module, framework, or external registrations not visible to static analysis.", parameter.Locations.FirstOrDefault());
                        continue;
                    }
                    if (matches.Select(r => DoctorAnalyzer.Key(r.Implementation) + r.Lifetime).Distinct().Count() > 1)
                        Add("TMD112", $"Potentially conflicting registrations for '{display}' have different implementations or lifetimes.",
                            "Review registration order and intended overrides in this application's composition root.", parameter.Locations.FirstOrDefault());
                    foreach (Registration registration in matches)
                    {
                        if (singleton && registration.Lifetime == "Scoped")
                            Add("TMD111", $"A singleton may capture a scoped dependency: {string.Join(" -> ", dependencyChain)}.",
                                "Align the service lifetimes or create an explicit scope for the operation; confirm the actual container configuration.", parameter.Locations.FirstOrDefault());
                        INamedTypeSymbol implementation = registration.Implementation;
                        if (implementation.TypeKind == TypeKind.Class && implementation.Locations.Any(l => l.IsInSource))
                            Visit(implementation, dependencyChain, singleton || registration.Lifetime == "Singleton", depth + 1);
                    }
                }
                active.Remove(DoctorAnalyzer.Key(type));
            }
            // Check singleton roots that own dependencies even when they are not mediator components.
            foreach (Registration root in registrations.Values.SelectMany(r => r).Where(r => r.Lifetime == "Singleton" && DoctorAnalyzer.Key(r.Implementation) == DoctorAnalyzer.Key(component)))
                Visit(root.Implementation, [root.Implementation.ToDisplayString()], true, 0);

            void Add(string id, string message, string recommendation, Location? location)
                => findings.Add(new DoctorFinding(id, FindingSeverity.Warning, FindingConfidence.Potential, path, message, recommendation, FindingLocations.From(location)));
        }

        void Register(INamedTypeSymbol service, INamedTypeSymbol implementation, string lifetime)
        {
            string key = DoctorAnalyzer.Key(service.OriginalDefinition);
            if (!registrations.TryGetValue(key, out List<Registration>? list)) registrations[key] = list = [];
            list.Add(new Registration(service, implementation, lifetime));
        }
        List<Registration>? Find(INamedTypeSymbol service)
        {
            if (!registrations.TryGetValue(DoctorAnalyzer.Key(service.OriginalDefinition), out List<Registration>? list)) return null;
            return list.Where(r => r.Service.IsUnboundGenericType || r.Service.TypeArguments.Any(a => a.TypeKind == TypeKind.TypeParameter) ||
                DoctorAnalyzer.Key(r.Service) == DoctorAnalyzer.Key(service)).ToList() is { Count: > 0 } matches ? matches : null;
        }
        bool BuiltIn(INamedTypeSymbol type)
        {
            string name = type.OriginalDefinition.ToDisplayString();
            if (name is "System.IServiceProvider" or "System.IServiceScopeFactory" or "Microsoft.Extensions.DependencyInjection.IServiceScopeFactory" or
                "Microsoft.Extensions.DependencyInjection.IServiceProviderIsService" or "Microsoft.Extensions.DependencyInjection.IServiceProviderIsKeyedService" or
                "System.Collections.Generic.IEnumerable<T>") return true;
            if (DoctorAnalyzer.IsContract(type, "ISender") || DoctorAnalyzer.IsContract(type, "IMediator") || DoctorAnalyzer.IsContract(type, "IPublisher")) return true;
            if (frameworkServices.Contains("AddLogging") && name.StartsWith("Microsoft.Extensions.Logging.ILogger", StringComparison.Ordinal)) return true;
            if (frameworkServices.Contains("AddOptions") && name.StartsWith("Microsoft.Extensions.Options.IOptions", StringComparison.Ordinal)) return true;
            if (frameworkServices.Contains("AddHttpClient") && name is "System.Net.Http.HttpClient" or "System.Net.Http.IHttpClientFactory") return true;
            return false;
        }
    }
}

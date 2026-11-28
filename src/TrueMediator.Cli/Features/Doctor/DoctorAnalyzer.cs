using TrueMediator.Cli.Common.Analysis;
using System.Xml;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrueMediator.Cli.Features.Doctor;

public sealed class DoctorAnalyzer
{
    private const string Contracts = "TrueMediator.Contracts";

    public async Task<DoctorReport> AnalyzeAsync(string? target, NotificationSeverity notificationSeverity = NotificationSeverity.Info,
        CancellationToken cancellationToken = default, string? framework = null)
    {
        var findings = new List<DoctorFinding>();
        var loader = new ProjectLoader(d => findings.Add(new DoctorFinding(d.Id == "TMA000" ? "TMD000" : d.Id,
            d.Severity, d.Confidence, d.Project, d.Message, d.Recommendation, d.Location)), framework);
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
        var components = new List<Component>();
        foreach (AnalysisProject project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (BaseTypeDeclarationSyntax declaration in (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                    if (model.GetDeclaredSymbol(declaration, cancellationToken) is INamedTypeSymbol type && seen.Add(Key(type))) components.Add(new Component(project, type));
            }
        }
        Request[] requests = components.Where(c => c.Type.TypeKind is TypeKind.Class or TypeKind.Struct && !c.Type.IsAbstract && !IsOpen(c.Type))
            .SelectMany(c => c.Type.AllInterfaces.Where(i => IsContract(i, "IRequest") || IsContract(i, "IStreamRequest")).Select(i => new Request(c, i))).ToArray();
        Handler[] handlers = components.Where(c => c.Type.TypeKind == TypeKind.Class && !c.Type.IsAbstract)
            .SelectMany(c => c.Type.AllInterfaces.Where(i => IsContract(i, "IRequestHandler") || IsContract(i, "IStreamRequestHandler")).Select(i => new Handler(c, i))).ToArray();
        Component[] notifications = components.Where(c => c.Type.TypeKind is TypeKind.Class or TypeKind.Struct && !c.Type.IsAbstract && !IsOpen(c.Type) && c.Type.AllInterfaces.Any(i => IsContract(i, "INotification"))).ToArray();
        Handler[] observers = components.Where(c => c.Type.TypeKind == TypeKind.Class && !c.Type.IsAbstract)
            .SelectMany(c => c.Type.AllInterfaces.Where(i => IsContract(i, "INotificationHandler")).Select(i => new Handler(c, i))).ToArray();
        Component[] behaviors = components.Where(c => c.Type.TypeKind == TypeKind.Class && !c.Type.IsAbstract && c.Type.AllInterfaces.Any(i => IsContract(i, "IPipelineBehavior") || IsContract(i, "IStreamPipelineBehavior"))).ToArray();
        var dispatches = new List<Dispatch>();
        var includedAssemblies = new HashSet<string>(StringComparer.Ordinal);
        var registeredBehaviors = new HashSet<string>(StringComparer.Ordinal);
        bool hasRegistration = false;
        foreach (AnalysisProject project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AnalyzeVersion(project);
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees.Where(t => File.Exists(t.FilePath)))
            {
                SemanticModel model = project.Compilation.GetSemanticModel(tree);
                foreach (InvocationExpressionSyntax call in (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    string name = CallName(call);
                    if (name == "AddTrueMediator" && IsServiceCollectionCall(call, model))
                    {
                        hasRegistration = true;
                        includedAssemblies.Add(project.Compilation.AssemblyName!);
                        if (call.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(c => CallName(c) == "UseEntityFrameworkTransactions") &&
                            project.Compilation.GetTypeByMetadataName("TrueMediator.EntityFrameworkCore.EntityFrameworkTransactionBehavior`3") is { } transactionBehavior)
                            registeredBehaviors.Add(Key(transactionBehavior));
                        foreach (TypeSyntax syntax in call.DescendantNodes().OfType<TypeSyntax>())
                        {
                            if (model.GetTypeInfo(syntax, cancellationToken).Type is not INamedTypeSymbol type) continue;
                            if (syntax.Parent is TypeOfExpressionSyntax || syntax.Parent is TypeArgumentListSyntax)
                            {
                                // Behavior registration does not itself opt its entire assembly into handler discovery.
                                InvocationExpressionSyntax? option = syntax.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault();
                                if (option != null && CallName(option) is "AddOpenBehavior" or "AddPipelineBehavior" or "AddStreamPipelineBehavior") registeredBehaviors.Add(Key(type.OriginalDefinition));
                                else if (option != null && CallName(option) is "RegisterServicesFromAssembly" or "AddHandlersFromAssemblyContaining") includedAssemblies.Add(type.ContainingAssembly.Name);
                            }
                        }
                    }
                    if (name is not ("Send" or "Publish" or "CreateStream") || !IsMediatorCall(call, model)) continue;
                    if (call.ArgumentList.Arguments.Count == 0) continue;
                    ArgumentSyntax? messageArgument = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText is "request" or "notification")
                        ?? call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText != "cancellationToken");
                    if (messageArgument == null || model.GetTypeInfo(messageArgument.Expression, cancellationToken).Type is not INamedTypeSymbol message) continue;
                    BaseTypeDeclarationSyntax? ownerSyntax = call.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
                    INamedTypeSymbol? ownerType = ownerSyntax == null ? null : model.GetDeclaredSymbol(ownerSyntax, cancellationToken) as INamedTypeSymbol;
                    Component? owner = components.FirstOrDefault(c => c.Project == project && ownerType != null && Key(c.Type) == Key(ownerType));
                    dispatches.Add(new Dispatch(owner, message, call.GetLocation()));
                    var method = model.GetSymbolInfo(call, cancellationToken).Symbol as IMethodSymbol;
                    bool passesToken = call.ArgumentList.Arguments.Any(a =>
                        model.GetTypeInfo(a.Expression, cancellationToken).Type?.ToDisplayString() == "System.Threading.CancellationToken" &&
                        a.Expression is not DefaultExpressionSyntax && a.Expression.ToString() != "default" &&
                        !(model.GetSymbolInfo(a.Expression, cancellationToken).Symbol is IPropertySymbol { Name: "None" } none &&
                            none.ContainingType.ToDisplayString() == "System.Threading.CancellationToken") &&
                        a.Expression is not ObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: 0 });
                    if (!passesToken && method?.Parameters.Any(p => p.Type.ToDisplayString() == "System.Threading.CancellationToken") == true)
                        Add("TMD104", FindingSeverity.Warning, FindingConfidence.Potential, project.Path,
                            $"{name} dispatch of '{message.ToDisplayString()}' does not propagate a cancellation token.",
                            "Pass the operation's cancellation token to the mediator call, or explicitly justify uncancellable work.", call.GetLocation());
                }
            }
        }

        foreach (Request request in requests)
        {
            Handler[] matches = handlers.Where(h => Matches(request, h)).ToArray();
            if (matches.Length == 0 && !findings.Any(f => f.Id == "TM007" && f.Project == request.Component.Project.Path))
                Add("TMD100", FindingSeverity.Warning, FindingConfidence.Potential, request.Component.Project.Path,
                    $"No handler was found for '{request.Component.Type.ToDisplayString()}'.",
                    "Implement the matching request handler and include its assembly in AddTrueMediator. A handler outside the analyzed target may exist.", request.Component.Type.Locations.FirstOrDefault());
            if (matches.Length > 1)
                Add("TMD101", FindingSeverity.Warning, FindingConfidence.Potential, request.Component.Project.Path,
                    $"'{request.Component.Type.ToDisplayString()}' has {matches.Length} possible handlers across analyzed projects: {string.Join(", ", matches.Select(h => h.Component.Type.ToDisplayString()).Order(StringComparer.Ordinal))}.",
                    "Ensure only one handler is included in each application registration scope; separate applications may intentionally use different handlers.", request.Component.Type.Locations.FirstOrDefault());
        }
        foreach (Component notification in notifications)
        {
            if (observers.Any(h => Key(h.Contract.TypeArguments[0]) == Key(notification.Type))) continue;
            Add("TMD102", notificationSeverity == NotificationSeverity.Warning ? FindingSeverity.Warning : FindingSeverity.Info,
                FindingConfidence.Potential, notification.Project.Path, $"Notification '{notification.Type.ToDisplayString()}' has no discovered subscribers.",
                "Add a notification handler if delivery is expected, or keep this informational when publishing without subscribers is intentional.", notification.Type.Locations.FirstOrDefault());
        }
        foreach (Handler handler in handlers.Concat(observers))
        {
            foreach (ISymbol member in handler.Contract.GetMembers().Where(m => m.Kind == SymbolKind.Method))
                if (handler.Component.Type.FindImplementationForInterfaceMember(member) == null && !IsOpen(handler.Component.Type))
                    Add("TMD103", FindingSeverity.Error, FindingConfidence.Confirmed, handler.Component.Project.Path,
                        $"'{handler.Component.Type.ToDisplayString()}' does not implement the required '{member.ToDisplayString()}' signature.",
                        "Implement the contract's Handle method with the exact response and CancellationToken signature.", handler.Component.Type.Locations.FirstOrDefault());
            if (!dispatches.Any(d => Key(d.Message) == Key(handler.Contract.TypeArguments[0])) && !IsOpen(handler.Component.Type))
                Add("TMD105", FindingSeverity.Info, FindingConfidence.Potential, handler.Component.Project.Path,
                    $"Handler '{handler.Component.Type.ToDisplayString()}' has no statically discovered dispatch/publish sites.",
                    "Check entry points, external consumers, and dynamically constructed messages before removing this potentially unused handler.", handler.Component.Type.Locations.FirstOrDefault());
            if (hasRegistration && !includedAssemblies.Contains(handler.Component.Type.ContainingAssembly.Name))
                Add("TMD106", FindingSeverity.Warning, FindingConfidence.Potential, handler.Component.Project.Path,
                    $"Handler '{handler.Component.Type.ToDisplayString()}' belongs to an assembly not included in discovered AddTrueMediator calls.",
                    "Include its assembly using AddHandlersFromAssemblyContaining<T>() or RegisterServicesFromAssembly, or verify that another application owns this handler.", handler.Component.Type.Locations.FirstOrDefault());
        }
        if (requests.Length + handlers.Length + notifications.Length + observers.Length + behaviors.Length == 0)
            Add("TMD001", FindingSeverity.Warning, FindingConfidence.Potential, path, "No TrueMediator components were discovered.",
                "Select the intended application or solution, reference TrueMediator, and resolve any incomplete-analysis findings.");
        if (projects.Length > 0 && !projects.Any(p => p.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest") != null))
            loader.Incomplete(path, "No usable TrueMediator.Contracts reference was found. This tool supports TrueMediator applications only.");
        if (requests.Length + handlers.Length + notifications.Length + observers.Length + behaviors.Length > 0 && !hasRegistration)
            Add("TMD107", FindingSeverity.Warning, FindingConfidence.Potential, path, "No AddTrueMediator registration was discovered in the analyzed source.",
                "Register TrueMediator in the application composition root. Registration in an external application or helper assembly may be outside this target.");
        foreach (Component behavior in behaviors.Where(b => !registeredBehaviors.Contains(Key(b.Type.OriginalDefinition))))
            Add("TMD108", FindingSeverity.Info, FindingConfidence.Potential, behavior.Project.Path,
                $"Behavior '{behavior.Type.ToDisplayString()}' is not referenced by a discovered pipeline registration.",
                "Register the behavior explicitly if it should execute; otherwise review whether it is intentionally unused.", behavior.Type.Locations.FirstOrDefault());

        AnalyzeCycles(handlers.Concat(observers).ToArray(), dispatches);
        DoctorConstraintAnalyzer.Analyze(projects, requests.Select(r => (r.Component.Type, r.Contract)).ToArray(),
            behaviors.Select(b => b.Type).ToArray(), registeredBehaviors, findings, cancellationToken);
        new DoctorDependencyAnalyzer(findings).Analyze(projects, handlers.Concat(observers).Select(h => (h.Component.Project.Path, h.Component.Type))
            .Concat(behaviors.Select(b => (b.Project.Path, b.Type))).DistinctBy(x => Key(x.Type)).ToArray(), cancellationToken);
        // Semantic uncertainty also applies to generator diagnostics; never claim a missing relationship is confirmed in a broken compilation.
        if (!loader.Complete)
            for (int i = 0; i < findings.Count; i++)
                if (findings[i].Severity == FindingSeverity.Error)
                    findings[i] = findings[i] with { Confidence = FindingConfidence.Potential };
        DoctorFinding[] ordered = findings.Distinct().OrderByDescending(f => f.Severity).ThenBy(f => f.Project, StringComparer.Ordinal)
            .ThenBy(f => f.Location?.File, StringComparer.Ordinal).ThenBy(f => f.Location?.Line ?? 0).ThenBy(f => f.Id, StringComparer.Ordinal)
            .ThenBy(f => f.Message, StringComparer.Ordinal).ToArray();
        return new DoctorReport(path, loader.Complete, projects.Length, requests.Select(r => Key(r.Component.Type)).Distinct().Count(),
            handlers.Select(h => Key(h.Component.Type)).Distinct().Count(), notifications.Length,
            observers.Select(h => Key(h.Component.Type)).Distinct().Count(), behaviors.Length,
            projects.Select(p => new AnalyzedProject(p.Path, p.Framework)).ToArray(), ordered);

        void Add(string id, FindingSeverity severity, FindingConfidence confidence, string project, string message, string fix, Location? location = null)
            => findings.Add(new DoctorFinding(id, severity, confidence, project, message, fix, FindingLocations.From(location)));

        void AnalyzeVersion(AnalysisProject project)
        {
            var contracts = project.Compilation.GetTypeByMetadataName("TrueMediator.Contracts.IRequest");
            if (contracts == null) return;
            Version version = contracts.ContainingAssembly.Identity.Version;
            if (version.Major != 3)
            {
                loader.Incomplete(project.Path, $"TrueMediator.Contracts {version} is outside the supported 3.x diagnostic model.");
                return;
            }
        }

        void AnalyzeCycles(Handler[] allHandlers, List<Dispatch> calls)
        {
            var edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var sites = new Dictionary<(string, string), Dispatch>();
            foreach (Dispatch call in calls.Where(d => d.Owner != null))
            {
                Handler[] owners = allHandlers.Where(h => Key(h.Component.Type) == Key(call.Owner!.Type)).ToArray();
                foreach (Handler owner in owners)
                {
                    string from = Key(owner.Contract.TypeArguments[0]);
                    string to = Key(call.Message);
                    if (!edges.TryGetValue(from, out HashSet<string>? next)) edges[from] = next = new(StringComparer.Ordinal);
                    next.Add(to); sites.TryAdd((from, to), call);
                }
            }
            // Tarjan's strongly connected components finds cycles without enumerating exponentially many paths.
            int index = 0;
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            var low = new Dictionary<string, int>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            var onStack = new HashSet<string>(StringComparer.Ordinal);
            foreach (string node in edges.Keys.Order(StringComparer.Ordinal)) if (!indices.ContainsKey(node)) Visit(node);
            void Visit(string node)
            {
                cancellationToken.ThrowIfCancellationRequested();
                indices[node] = low[node] = index++;
                stack.Push(node); onStack.Add(node);
                foreach (string next in edges.GetValueOrDefault(node, []).Order(StringComparer.Ordinal))
                {
                    if (!indices.ContainsKey(next)) { Visit(next); low[node] = Math.Min(low[node], low[next]); }
                    else if (onStack.Contains(next)) low[node] = Math.Min(low[node], indices[next]);
                }
                if (low[node] != indices[node]) return;
                var group = new List<string>(); string item;
                do { item = stack.Pop(); onStack.Remove(item); group.Add(item); } while (item != node);
                if (group.Count == 1 && !edges.GetValueOrDefault(node, []).Contains(node)) return;
                group.Sort(StringComparer.Ordinal);
                Dispatch site = sites.First(p => group.Contains(p.Key.Item1) && group.Contains(p.Key.Item2)).Value;
                Add("TMD109", FindingSeverity.Warning, FindingConfidence.Potential, site.Owner!.Project.Path,
                    $"Potential circular dispatch among: {string.Join(", ", group.Select(n => n[(n.IndexOf("::", StringComparison.Ordinal) + 2)..]))}.",
                    "Review the handler dispatch relationships and introduce a terminating condition or remove the cycle. Static calls may follow mutually exclusive runtime branches.", site.Location);
            }
        }
    }

    internal static bool IsContract(INamedTypeSymbol type, string name) => type.Name == name &&
        type.ContainingNamespace.ToDisplayString() == Contracts && type.ContainingAssembly.Name == "TrueMediator.Contracts";
    internal static string Key(ITypeSymbol type) => type.ContainingAssembly?.Name + "::" + type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    private static bool IsOpen(INamedTypeSymbol type) => type.TypeParameters.Length > 0 || type.ContainingType is { } parent && IsOpen(parent);
    internal static string CallName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => ""
    };
    internal static bool IsServiceCollectionCall(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (call.Expression is not MemberAccessExpressionSyntax member) return false;
        ITypeSymbol? type = model.GetTypeInfo(member.Expression).Type;
        return type?.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.IServiceCollection" ||
            type?.AllInterfaces.Any(i => i.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.IServiceCollection") == true;
    }
    private static bool IsMediatorCall(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (call.Expression is not MemberAccessExpressionSyntax member) return false;
        ITypeSymbol? type = model.GetTypeInfo(member.Expression).Type;
        return type is INamedTypeSymbol named && (IsContract(named, "ISender") || IsContract(named, "IMediator") || IsContract(named, "IPublisher") ||
            named.AllInterfaces.Any(i => IsContract(i, "ISender") || IsContract(i, "IPublisher")));
    }
    private static bool Matches(Request request, Handler handler)
    {
        if (handler.Contract.TypeArguments.Length == 0 || Key(request.Component.Type) != Key(handler.Contract.TypeArguments[0])) return false;
        bool stream = request.Contract.Name == "IStreamRequest";
        if (stream != (handler.Contract.Name == "IStreamRequestHandler")) return false;
        return request.Contract.TypeArguments.Length == 0 ? handler.Contract.TypeArguments.Length == 1 :
            handler.Contract.TypeArguments.Length == 2 && Key(request.Contract.TypeArguments[0]) == Key(handler.Contract.TypeArguments[1]);
    }
}

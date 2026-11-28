using Microsoft.CodeAnalysis;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Explorer;

internal sealed class ExplorerComponentBuilder(AnalysisType[] catalog, RegistrationScope[] scopes,
    GeneratedDispatchModel[] generated, ExplorerInvocation[] calls)
{
    internal ExplorerComponent Build(AnalysisType entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        INamedTypeSymbol type = entry.Symbol;
        ExplorerComponentKind[] kinds = ExplorerSymbols.Kinds(type);
        INamedTypeSymbol[] messages = AnalysisSymbols.MessageContracts(type);
        var shapes = messages.Select(c => Message(type, c)).ToList();
        foreach (INamedTypeSymbol contract in type.AllInterfaces.Where(AnalysisSymbols.HandlerContract))
        {
            if (contract.Name == "INotificationHandler") continue;
            shapes.Add(new ExplorerMessage(AnalysisSymbols.Display(contract.TypeArguments[0]),
                contract.TypeArguments.Length > 1 ? AnalysisSymbols.Display(contract.TypeArguments[1]) : null,
                contract.Name == "IStreamRequestHandler", contract.TypeArguments.Length == 1));
        }
        var relationships = new List<ExplorerRelationship>();
        foreach (INamedTypeSymbol contract in messages) AddMessageRelationships(type, contract, false, relationships);
        if (kinds.Contains(ExplorerComponentKind.Notification)) AddMessageRelationships(type, null, true, relationships);
        foreach (INamedTypeSymbol contract in type.AllInterfaces.Where(AnalysisSymbols.HandlerContract))
        {
            ITypeSymbol message = contract.TypeArguments[0];
            AnalysisType? target = catalog.FirstOrDefault(c => AnalysisSymbols.Key(c.Symbol) == AnalysisSymbols.Key(message));
            relationships.Add(new ExplorerRelationship(contract.Name == "INotificationHandler" ? "notification" : "request", null,
                target == null ? null : AnalysisSymbols.Key(target.Symbol), AnalysisSymbols.Display(message),
                target != null ? ExplorerResolution.Resolved : ExplorerResolution.Unresolved,
                target != null ? "Declared by the handler contract." : "Declared by the handler contract, but the message declaration is outside the discovered catalog."));
        }
        var dependencies = new List<ExplorerDependency>();
        if (type.AllInterfaces.Any(AnalysisSymbols.HandlerContract) || kinds.Any(k => k is ExplorerComponentKind.Behavior or ExplorerComponentKind.StreamBehavior or ExplorerComponentKind.NotificationStrategy))
            foreach (IMethodSymbol constructor in type.InstanceConstructors.Where(c => !c.IsStatic && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)
                .OrderBy(c => c.ToDisplayString(), StringComparer.Ordinal))
                foreach (IParameterSymbol parameter in constructor.Parameters)
                    dependencies.Add(new ExplorerDependency(AnalysisSymbols.Display(parameter.Type), parameter.Name, constructor.ToDisplayString(),
                        parameter.HasExplicitDefaultValue, FindingLocations.From(parameter.Locations.FirstOrDefault())));
        ExplorerCallSite[] sites = calls.Select(c => MatchCall(c, type)).OfType<ExplorerCallSite>().ToArray();
        // Handler views also show where their message is dispatched or published.
        foreach (INamedTypeSymbol contract in type.AllInterfaces.Where(AnalysisSymbols.HandlerContract))
            if (contract.TypeArguments[0] is INamedTypeSymbol message)
                sites = sites.Concat(calls.Select(c => MatchCall(c, message)).OfType<ExplorerCallSite>()).Distinct().ToArray();
        var pipelines = new List<ExplorerPipeline>();
        var pipelineMessages = messages.Select(c => (Type: type, Contract: c)).ToList();
        foreach (INamedTypeSymbol handlerContract in type.AllInterfaces.Where(i => AnalysisSymbols.HandlerContract(i) && i.Name != "INotificationHandler"))
            if (handlerContract.TypeArguments[0] is INamedTypeSymbol request)
                pipelineMessages.AddRange(AnalysisSymbols.MessageContracts(request).Select(c => (request, c)));
        foreach (var pair in pipelineMessages.DistinctBy(p => AnalysisSymbols.Key(p.Type) + AnalysisSymbols.Key(p.Contract)))
            foreach (RegistrationScope scope in scopes)
            {
                INamedTypeSymbol message = pair.Type;
                INamedTypeSymbol contract = pair.Contract;
                GeneratedPipeline? pipeline = generated.First(g => g.Scope == scope.Id).Pipelines.FirstOrDefault(p =>
                    AnalysisSymbols.Key(p.Request) == AnalysisSymbols.Key(message) && p.Stream == (contract.Name == "IStreamRequest"));
                bool relevant = pipeline != null || scope.Assemblies.Any(a => a.Identity.Equals(message.ContainingAssembly.Identity)) ||
                    Candidates(message, contract, false).Any(h => scope.Assemblies.Any(a => a.Identity.Equals(h.Symbol.ContainingAssembly.Identity)));
                if (!relevant) continue;
                pipelines.Add(Pipeline(scope, message, contract, pipeline));
            }
        foreach (var pair in pipelineMessages.DistinctBy(p => AnalysisSymbols.Key(p.Type) + AnalysisSymbols.Key(p.Contract)))
            if (!pipelines.Any(p => p.RequestType == AnalysisSymbols.Display(pair.Type) && p.IsStream == (pair.Contract.Name == "IStreamRequest")))
                pipelines.Add(new ExplorerPipeline(null, AnalysisSymbols.Display(pair.Type), pair.Contract.TypeArguments.Length > 0 ? AnalysisSymbols.Display(pair.Contract.TypeArguments[0]) : null,
                    pair.Contract.Name == "IStreamRequest", ExplorerResolution.Unknown,
                    "No applicable composition root was discovered for this message; applicable behaviors cannot be determined.", []));
        if (kinds.Any(k => k is ExplorerComponentKind.Behavior or ExplorerComponentKind.StreamBehavior))
            foreach (RegistrationScope scope in scopes)
                foreach (GeneratedPipeline pipeline in generated.First(g => g.Scope == scope.Id).Pipelines.Where(p =>
                    p.Behaviors.Any(b => AnalysisSymbols.Key(b.OriginalDefinition) == AnalysisSymbols.Key(type.OriginalDefinition))))
                    pipelines.Add(new ExplorerPipeline(scope.Id, AnalysisSymbols.Display(pipeline.Request), AnalysisSymbols.Display(pipeline.Response), pipeline.Stream,
                        scope.Valid ? ExplorerResolution.Resolved : ExplorerResolution.Unknown,
                        "Generated pipeline containing this behavior; runtime execution is not verified.", Applications(scope, pipeline)));
        return new ExplorerComponent(AnalysisSymbols.Key(type), type.Name, AnalysisSymbols.Display(type), type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(),
            entry.Project, type.ContainingAssembly.Name, entry.External, type.IsAbstract, AnalysisSymbols.Open(type), kinds,
            type.AllInterfaces.Where(i => i.ContainingNamespace.ToDisplayString() is "TrueMediator.Contracts" or "TrueMediator").Select(AnalysisSymbols.Display).Order(StringComparer.Ordinal).ToArray(),
            type.Locations.Select(FindingLocations.From).OfType<SourceLocation>().Distinct().OrderBy(l => l.File, StringComparer.Ordinal).ThenBy(l => l.Line).ThenBy(l => l.Column).ToArray(),
            shapes.Distinct().OrderBy(m => m.RequestType, StringComparer.Ordinal).ThenBy(m => m.ResponseType, StringComparer.Ordinal).ToArray(), dependencies,
            relationships.Distinct().OrderBy(r => r.Scope, StringComparer.Ordinal).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.TargetType, StringComparer.Ordinal).ToArray(),
            Registrations(entry, kinds), sites.Where(s => s.Operation != "Publish").ToArray(), sites.Where(s => s.Operation == "Publish").ToArray(), pipelines);
    }

    private ExplorerPipeline Pipeline(RegistrationScope scope, INamedTypeSymbol message, INamedTypeSymbol contract, GeneratedPipeline? pipeline)
        => new(scope.Id, AnalysisSymbols.Display(message), contract.TypeArguments.Length > 0 ? AnalysisSymbols.Display(contract.TypeArguments[0]) : null,
            contract.Name == "IStreamRequest", pipeline != null && scope.Valid ? ExplorerResolution.Resolved : ExplorerResolution.Unknown,
            pipeline != null && scope.Valid ? "Applicable behaviors read from the trusted generator's dispatch output. Runtime execution is not verified."
                : "A valid generated dispatch pipeline is unavailable. An empty behavior list does not establish that no behaviors apply.",
            pipeline == null ? [] : Applications(scope, pipeline));

    private ExplorerBehaviorApplication[] Applications(RegistrationScope scope, GeneratedPipeline pipeline)
        => pipeline.Behaviors.Select(b => new ExplorerBehaviorApplication(FindId(b), AnalysisSymbols.Display(b),
            scope.Valid ? ExplorerResolution.Resolved : ExplorerResolution.Unknown, "Included in the source-generated request dispatch.")).ToArray();

    private ExplorerRegistration[] Registrations(AnalysisType entry, ExplorerComponentKind[] kinds)
    {
        if (!kinds.Any(k => k is ExplorerComponentKind.RequestHandler or ExplorerComponentKind.StreamHandler or ExplorerComponentKind.NotificationHandler or
            ExplorerComponentKind.Behavior or ExplorerComponentKind.StreamBehavior or ExplorerComponentKind.NotificationStrategy))
            return [new ExplorerRegistration(null, null, ExplorerRegistrationStatus.NotRequired, "Message types do not require DI registration; their handlers do.", null)];
        if (scopes.Length == 0)
            return [new ExplorerRegistration(null, null, ExplorerRegistrationStatus.Unknown, "No AddTrueMediator composition root was discovered in the target.", null)];
        return scopes.Select(scope =>
        {
            GeneratedDispatchModel model = generated.First(g => g.Scope == scope.Id);
            bool registered = model.RegisteredTypes.Contains(AnalysisSymbols.Key(entry.Symbol.OriginalDefinition));
            bool configured = scope.Behaviors.Any(b => AnalysisSymbols.Key(b.Type.OriginalDefinition) == AnalysisSymbols.Key(entry.Symbol.OriginalDefinition));
            ExplorerRegistrationStatus status = !scope.DiscoveryKnown ? ExplorerRegistrationStatus.Unknown : !scope.Valid ? ExplorerRegistrationStatus.Invalid
                : registered ? ExplorerRegistrationStatus.Registered : configured ? ExplorerRegistrationStatus.Configured : ExplorerRegistrationStatus.NotRegistered;
            string explanation = status switch
            {
                ExplorerRegistrationStatus.Registered => "Included in generated DI registration. Execution of the composition root is not verified.",
                ExplorerRegistrationStatus.Configured => "Configured as a behavior but not instantiated in this scope's generated pipelines; constraints may exclude all requests.",
                ExplorerRegistrationStatus.NotRegistered => "Not registered by this scope's generated TrueMediator configuration. Manual or external registrations are not verified.",
                ExplorerRegistrationStatus.Invalid => "This composition root has generator errors; registration cannot be treated as valid.",
                _ => "Discovery or compilation is incomplete for this composition root."
            };
            return new ExplorerRegistration(scope.Id, scope.Project.Path, status, explanation, scope.Location);
        }).ToArray();
    }

    private void AddMessageRelationships(INamedTypeSymbol message, INamedTypeSymbol? contract, bool notification, List<ExplorerRelationship> result)
    {
        string kind = notification ? "subscriber" : "handler";
        AnalysisType[] candidates = Candidates(message, contract, notification);
        RegistrationScope[] relevant = scopes.Where(s => s.Assemblies.Any(a => a.Identity.Equals(message.ContainingAssembly.Identity)) ||
            candidates.Any(h => s.Assemblies.Any(a => a.Identity.Equals(h.Symbol.ContainingAssembly.Identity))) ||
            generated.First(g => g.Scope == s.Id).Pipelines.Any(p => AnalysisSymbols.Key(p.Request) == AnalysisSymbols.Key(message)) ||
            generated.First(g => g.Scope == s.Id).Subscribers.ContainsKey(AnalysisSymbols.Key(message))).ToArray();
        if (relevant.Length == 0)
        {
            Add(null, candidates, candidates.Length == 0 ? ExplorerResolution.Unresolved : !notification && candidates.Length > 1 ? ExplorerResolution.Ambiguous : ExplorerResolution.Inferred,
                "Source contract candidates only; no applicable composition root was discovered. Runtime registration is unresolved.");
            return;
        }
        foreach (RegistrationScope scope in relevant)
        {
            AnalysisType[] included = candidates.Where(h => scope.Assemblies.Any(a => a.Identity.Equals(h.Symbol.ContainingAssembly.Identity))).ToArray();
            if (scope.Valid)
            {
                GeneratedDispatchModel model = generated.First(g => g.Scope == scope.Id);
                IReadOnlyList<INamedTypeSymbol> actual = notification ? model.Subscribers.GetValueOrDefault(AnalysisSymbols.Key(message), [])
                    : model.Pipelines.Where(p => AnalysisSymbols.Key(p.Request) == AnalysisSymbols.Key(message) && p.Stream == (contract?.Name == "IStreamRequest")).Select(p => p.Handler).ToArray();
                if (actual.Count > 0) included = catalog.Where(c => actual.Any(a => AnalysisSymbols.Key(a.OriginalDefinition) == AnalysisSymbols.Key(c.Symbol.OriginalDefinition))).ToArray();
            }
            ExplorerResolution resolution = !scope.DiscoveryKnown ? ExplorerResolution.Unknown : !notification && included.Length > 1 ? ExplorerResolution.Ambiguous
                : included.Length == 0 ? ExplorerResolution.Unresolved : !scope.Valid ? ExplorerResolution.Unknown : ExplorerResolution.Resolved;
            Add(scope.Id, included, resolution, resolution switch
            {
                ExplorerResolution.Resolved => notification ? "All discovered subscribers in this registration scope." : "Unique handler contract in this registration scope.",
                ExplorerResolution.Ambiguous => "Multiple matching request handlers are included in the same registration scope.",
                ExplorerResolution.Unresolved => notification ? "No subscribers are included in this registration scope; publishing without subscribers may be intentional." : "No matching handler is included in this registration scope.",
                _ => "The composition root cannot be fully resolved; these candidates are not verified registrations."
            });
        }
        void Add(string? scope, AnalysisType[] entries, ExplorerResolution resolution, string explanation)
        {
            if (entries.Length == 0) result.Add(new ExplorerRelationship(kind, scope, null, null, resolution, explanation));
            else foreach (AnalysisType entry in entries)
                result.Add(new ExplorerRelationship(kind, scope, AnalysisSymbols.Key(entry.Symbol), AnalysisSymbols.Display(entry.Symbol), resolution, explanation));
        }
    }

    private AnalysisType[] Candidates(INamedTypeSymbol message, INamedTypeSymbol? requestContract, bool notification) => catalog.Where(c =>
        c.Symbol.TypeKind == TypeKind.Class && !c.Symbol.IsAbstract && !AnalysisSymbols.Open(c.Symbol) && c.Symbol.AllInterfaces.Any(i =>
            AnalysisSymbols.HandlerContract(i) && AnalysisSymbols.Key(i.TypeArguments[0]) == AnalysisSymbols.Key(message) &&
            (notification ? i.Name == "INotificationHandler" : i.Name != "INotificationHandler" &&
                (i.Name == "IStreamRequestHandler") == (requestContract?.Name == "IStreamRequest") &&
                (requestContract!.TypeArguments.Length == 0 ? i.TypeArguments.Length == 1 : i.TypeArguments.Length == 2 &&
                    AnalysisSymbols.Key(i.TypeArguments[1]) == AnalysisSymbols.Key(requestContract.TypeArguments[0]))))).ToArray();

    private string? FindId(INamedTypeSymbol type) => catalog.FirstOrDefault(c => AnalysisSymbols.Key(c.Symbol.OriginalDefinition) == AnalysisSymbols.Key(type.OriginalDefinition)) is { } entry
        ? AnalysisSymbols.Key(entry.Symbol) : null;

    private static ExplorerMessage Message(INamedTypeSymbol message, INamedTypeSymbol contract) => new(AnalysisSymbols.Display(message), contract.TypeArguments.Length == 0 ? null : AnalysisSymbols.Display(contract.TypeArguments[0]),
        contract.Name == "IStreamRequest", contract.TypeArguments.Length == 0);

    private static ExplorerCallSite? MatchCall(ExplorerInvocation call, INamedTypeSymbol message)
    {
        if (call.Message == null) return null;
        bool notification = message.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "INotification"));
        bool stream = message.AllInterfaces.Any(i => AnalysisSymbols.Contract(i, "IStreamRequest"));
        if (call.Site.Operation == "Publish" ? !notification : call.Site.Operation == "CreateStream" ? !stream : notification || stream) return null;
        if (AnalysisSymbols.Key(call.Message) == AnalysisSymbols.Key(message)) return call.Site;
        bool possible = message.AllInterfaces.Any(i => AnalysisSymbols.Key(i) == AnalysisSymbols.Key(call.Message));
        for (INamedTypeSymbol? parent = message.BaseType; parent != null; parent = parent.BaseType)
            possible |= AnalysisSymbols.Key(parent) == AnalysisSymbols.Key(call.Message);
        return possible ? call.Site with { Resolution = ExplorerResolution.Inferred, Explanation = "The static argument type could refer to this component; its runtime message type is unknown." } : null;
    }
}

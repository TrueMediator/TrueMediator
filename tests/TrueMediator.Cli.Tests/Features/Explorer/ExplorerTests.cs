using System.Text.Json;
using TrueMediator.Cli.Common.Analysis;
using TrueMediator.Cli.Features.Explorer;
using Xunit;

namespace TrueMediator.Cli.Tests.Features.Explorer;

public sealed class ExplorerTests
{
    [Fact]
    public async Task Lists_all_supported_component_kinds_and_source_locations()
    {
        using var fixture = new ExplorerFixture();
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(ExplorerFixture.Source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        Assert.Equal(ExplorerSelection.All, report.Selection);
        foreach (ExplorerComponentKind kind in Enum.GetValues<ExplorerComponentKind>().Where(k => k != ExplorerComponentKind.NotificationStrategy))
            Assert.Contains(report.Components, c => c.Kinds.Contains(kind));
        Assert.Contains(report.Components, c => c.Kinds.Contains(ExplorerComponentKind.NotificationStrategy) && c.External);
        Assert.All(report.Components.Where(c => !c.External), c => Assert.Contains(c.Locations, l => l.Line > 0 && l.Column > 0 && File.Exists(l.File)));
        Assert.Contains(report.Components, c => c.Name == "Trace" && c.OpenGeneric);
        Assert.Contains(report.Components.Single(c => c.Name == "Save").Kinds, k => k == ExplorerComponentKind.Request);
    }

    [Fact]
    public async Task Request_and_notification_relationships_resolve_per_composition_root()
    {
        using var fixture = new ExplorerFixture();
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(ExplorerFixture.Source));
        ExplorerComponent ping = report.Components.Single(c => c.Name == "Ping");
        ExplorerRelationship handler = Assert.Single(ping.Relationships);
        Assert.Equal("Orders.PingHandler", handler.TargetType);
        Assert.Equal(ExplorerResolution.Resolved, handler.Resolution);
        Assert.Equal("Orders.Ping", Assert.Single(ping.Messages).RequestType);
        Assert.Equal("string", Assert.Single(ping.Messages).ResponseType);
        ExplorerComponent notice = report.Components.Single(c => c.Name == "Notice");
        Assert.Equal(2, notice.Relationships.Count(r => r.Kind == "subscriber" && r.Resolution == ExplorerResolution.Resolved));
        Assert.Single(notice.Publishes);
        Assert.Single(ping.Dispatches);
        Assert.Equal("Send", ping.Dispatches[0].Operation);
        Assert.True(ping.Dispatches[0].Location?.Line > 0);
        ExplorerComponent handlerComponent = report.Components.Single(c => c.Name == "PingHandler");
        Assert.Contains(handlerComponent.Relationships, r => r.Kind == "request" && r.TargetId == ping.Id);
        Assert.Single(handlerComponent.Dispatches);
        Assert.Contains(handlerComponent.Registrations, r => r.Status == ExplorerRegistrationStatus.Registered);
        Assert.Equal(ExplorerRegistrationStatus.NotRequired, Assert.Single(ping.Registrations).Status);
    }

    [Fact]
    public async Task Generated_pipelines_respect_generic_constraints_void_requests_and_streams()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Source.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())",
            "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddOpenBehavior(typeof(Trace<,>)).AddOpenBehavior(typeof(Values<,>)).AddStreamPipelineBehavior(typeof(StreamTrace<,>))");
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerPipeline text = Assert.Single(report.Components.Single(c => c.Name == "Ping").Pipelines);
        Assert.Equal(ExplorerResolution.Resolved, text.Resolution);
        Assert.Contains(text.Behaviors, b => b.Type == "Orders.Trace<Orders.Ping, string>");
        Assert.DoesNotContain(text.Behaviors, b => b.Type.Contains("Values"));
        ExplorerPipeline count = Assert.Single(report.Components.Single(c => c.Name == "Count").Pipelines);
        Assert.Contains(count.Behaviors, b => b.Type == "Orders.Values<Orders.Count, int>");
        Assert.Contains(report.Components.Single(c => c.Name == "CountHandler").Pipelines.Single().Behaviors, b => b.Type.Contains("Values"));
        Assert.Contains(report.Components.Single(c => c.Name == "Values").Pipelines, p => p.RequestType == "Orders.Count");
        ExplorerPipeline stream = Assert.Single(report.Components.Single(c => c.Name == "Numbers").Pipelines);
        Assert.True(stream.IsStream);
        Assert.Single(stream.Behaviors);
        Assert.StartsWith("Orders.StreamTrace<", stream.Behaviors[0].Type);
        Assert.Equal("CreateStream", Assert.Single(report.Components.Single(c => c.Name == "Numbers").Dispatches).Operation);
        Assert.True(Assert.Single(report.Components.Single(c => c.Name == "Save").Messages).ReturnsVoid);
        Assert.Contains(report.Components.Single(c => c.Name == "Save").Pipelines.Single().Behaviors, b => b.Type.Contains("TrueMediator.Contracts.Unit"));
    }

    [Fact]
    public async Task Filters_by_project_namespace_and_type_without_losing_relationship_targets()
    {
        using var fixture = new ExplorerFixture();
        string project = fixture.Project(ExplorerFixture.Source);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(project, new ExplorerOptions(Project: "APP", Namespace: "orders", Type: ExplorerComponentKind.Request));
        Assert.True(report.Complete);
        Assert.Equal(3, report.Components.Count);
        Assert.All(report.Components, c => Assert.Equal("Orders", c.Namespace));
        Assert.All(report.Components, c => Assert.Contains(ExplorerComponentKind.Request, c.Kinds));
        Assert.True(report.TotalComponents > report.Components.Count);
        ExplorerComponent ping = report.Components.Single(c => c.Name == "Ping");
        Assert.Contains(ping.Relationships, r => r.TargetType == "Orders.PingHandler" && r.TargetId != null);
        ExplorerReport empty = await new ExplorerAnalyzer().AnalyzeAsync(project, new ExplorerOptions(Namespace: "Order"));
        Assert.Empty(empty.Components);
    }

    [Theory]
    [InlineData("ping", 2)]
    [InlineData("ORDERS.PING", 2)]
    [InlineData("not-present", 0)]
    public async Task Search_matches_full_and_partial_names_case_insensitively(string query, int expected)
    {
        using var fixture = new ExplorerFixture();
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(ExplorerFixture.Source), view: ExplorerView.Search, query: query);
        Assert.Equal(expected, report.Components.Count);
        Assert.Equal(expected == 0 ? ExplorerSelection.NotFound : ExplorerSelection.Matches, report.Selection);
    }

    [Fact]
    public async Task Inspect_prefers_exact_names_and_reports_ambiguity_instead_of_picking_a_type()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + "namespace One {" + ExplorerFixture.Ping + "} namespace Two {" + ExplorerFixture.Ping + "}";
        string project = fixture.Project(source);
        ExplorerReport ambiguous = await new ExplorerAnalyzer().AnalyzeAsync(project, view: ExplorerView.Inspect, query: "Ping");
        Assert.Equal(ExplorerSelection.Ambiguous, ambiguous.Selection);
        Assert.Equal(2, ambiguous.Components.Count);
        ExplorerReport exact = await new ExplorerAnalyzer().AnalyzeAsync(project, view: ExplorerView.Inspect, query: "One.Ping");
        Assert.Equal("One.Ping", Assert.Single(exact.Components).FullName);
        ExplorerReport byId = await new ExplorerAnalyzer().AnalyzeAsync(project, view: ExplorerView.Inspect, query: exact.Components[0].Id);
        Assert.Equal(ExplorerSelection.Single, byId.Selection);
        Assert.Equal(exact.Components[0].Id, Assert.Single(byId.Components).Id);
        Assert.Equal(1, (await new InspectHandler().Handle(new Inspect(project, "Ping"), default)).ExitCode);
        Assert.Equal(1, (await new InspectHandler().Handle(new Inspect(project, "Absent"), default)).ExitCode);
        Assert.Equal(0, (await new SearchHandler().Handle(new Search(project, "Absent"), default)).ExitCode);
    }

    [Fact]
    public async Task Finds_handler_constructor_dependencies_and_their_locations()
    {
        using var fixture = new ExplorerFixture();
        string source = (ExplorerFixture.Usings + ExplorerFixture.Bootstrap + ExplorerFixture.Ping)
            .Replace("class PingHandler :", "class PingHandler(IServiceProvider provider, IEnumerable<IDisposable> items, int optional = 4) :");
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerComponent handler = report.Components.Single(c => c.Name == "PingHandler");
        Assert.Equal(3, handler.Dependencies.Count);
        Assert.Contains(handler.Dependencies, d => d.Type == "System.IServiceProvider" && d.Parameter == "provider" && d.Location?.Line > 0);
        Assert.Contains(handler.Dependencies, d => d.Parameter == "optional" && d.Optional);
        Assert.Contains(handler.Dependencies, d => d.Type == "System.Collections.Generic.IEnumerable<System.IDisposable>");
    }

    [Fact]
    public async Task Independent_applications_do_not_create_false_handler_ambiguity()
    {
        using var fixture = new ExplorerFixture();
        string messages = fixture.Project(ExplorerFixture.Usings + "public sealed record Shared : IRequest;", "Messages");
        string handler = "public sealed class Handler : IRequestHandler<Shared> { public Task Handle(Shared r,CancellationToken t)=>Task.CompletedTask; }";
        string one = fixture.Project(ExplorerFixture.Usings + "namespace One {" + ExplorerFixture.Bootstrap + handler + "}", "One", messages);
        string two = fixture.Project(ExplorerFixture.Usings + "namespace Two {" + ExplorerFixture.Bootstrap + handler + "}", "Two", messages);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Solution(one, two));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        Assert.Equal(3, report.Projects.Count);
        ExplorerComponent shared = report.Components.Single(c => c.Name == "Shared");
        Assert.Equal(2, shared.Relationships.Count);
        Assert.All(shared.Relationships, r => Assert.Equal(ExplorerResolution.Resolved, r.Resolution));
        Assert.Equal(2, shared.Relationships.Select(r => r.Scope).Distinct().Count());
        ExplorerReport filtered = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Folder, new ExplorerOptions(Project: "Messages"));
        Assert.Single(filtered.Components);
    }

    [Fact]
    public async Task Conflicting_handlers_missing_handlers_and_empty_subscriptions_are_explicit()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + ExplorerFixture.Bootstrap + ExplorerFixture.Ping + """
            public sealed class Other : IRequestHandler<Ping,string> { public Task<string> Handle(Ping r,CancellationToken t)=>Task.FromResult("x"); }
            public sealed record Lost : IRequest;
            public sealed record Notice : INotification;
            """;
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        Assert.All(report.Components.Single(c => c.Name == "Ping").Relationships, r => Assert.Equal(ExplorerResolution.Ambiguous, r.Resolution));
        Assert.Equal(ExplorerResolution.Unresolved, Assert.Single(report.Components.Single(c => c.Name == "Lost").Relationships).Resolution);
        Assert.Equal(ExplorerResolution.Unresolved, Assert.Single(report.Components.Single(c => c.Name == "Notice").Relationships).Resolution);
        Assert.Contains(report.Diagnostics, d => d.Id == "TM004");
        Assert.All(report.Components.Single(c => c.Name == "Ping").Pipelines, p => Assert.Equal(ExplorerResolution.Unknown, p.Resolution));
    }

    [Fact]
    public async Task Abstract_message_dispatch_is_inferred_and_unrelated_send_calls_are_ignored()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + ExplorerFixture.Bootstrap + ExplorerFixture.Ping + """
            public sealed class Entry(ISender sender)
            {
                public Task<string> Run(IRequest<string> message,CancellationToken token) => sender.Send(message,token);
            }
            public sealed class Client { public void Send(Ping ping) {} }
            public sealed class OtherEntry(Client client) { public void Run()=>client.Send(new Ping()); }
            """;
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        Assert.Single(report.Calls);
        Assert.Equal(ExplorerResolution.Unknown, report.Calls[0].Resolution);
        ExplorerComponent ping = report.Components.Single(c => c.Name == "Ping");
        Assert.Equal(ExplorerResolution.Inferred, Assert.Single(ping.Dispatches).Resolution);
    }

    [Fact]
    public async Task Incomplete_loading_preserves_discoverable_components_and_never_executes_targets()
    {
        using var fixture = new ExplorerFixture();
        string project = fixture.Project(ExplorerFixture.Source);
        string marker = Path.Combine(fixture.Folder, "executed.txt");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"<Target Name=\"Custom\" BeforeTargets=\"Build\"><WriteLinesToFile File=\"{marker}\" Lines=\"executed\" /></Target></Project>"));
        var handler = new ListComponentsHandler();
        var result = await handler.Handle(new ListComponents(project, new ExplorerOptions(Format: ExplorerOutputFormat.Json)), default);
        Assert.Equal(2, result.ExitCode);
        Assert.False(File.Exists(marker));
        Assert.False(result.StandardError);
        using JsonDocument json = JsonDocument.Parse(result.Message);
        Assert.False(json.RootElement.GetProperty("complete").GetBoolean());
        Assert.NotEmpty(json.RootElement.GetProperty("components").EnumerateArray());
        Assert.Contains(json.RootElement.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("id").GetString() == "TMA000");
    }

    [Fact]
    public async Task Json_is_deterministic_and_missing_targets_return_incomplete_reports()
    {
        using var fixture = new ExplorerFixture();
        string project = fixture.Project(ExplorerFixture.Source);
        var options = new ExplorerOptions(Format: ExplorerOutputFormat.Json);
        var handler = new ListComponentsHandler();
        var one = await handler.Handle(new ListComponents(project, options), default);
        var two = await handler.Handle(new ListComponents(project, options), default);
        Assert.Equal(0, one.ExitCode);
        Assert.Equal(one.Message, two.Message);
        var missing = await handler.Handle(new ListComponents(Path.Combine(fixture.Folder, "missing.csproj"), options), default);
        Assert.Equal(2, missing.ExitCode);
        using JsonDocument json = JsonDocument.Parse(missing.Message);
        Assert.Empty(json.RootElement.GetProperty("components").EnumerateArray());
        Assert.False(json.RootElement.GetProperty("complete").GetBoolean());
    }

    [Fact]
    public async Task Cancellation_and_empty_search_are_handled()
    {
        using var fixture = new ExplorerFixture();
        string project = fixture.Project(ExplorerFixture.Source);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ExplorerAnalyzer().AnalyzeAsync(project, cancellationToken: cts.Token));
        Assert.Equal(1, (await new SearchHandler().Handle(new Search(project, " "), default)).ExitCode);
    }

    [Fact]
    public async Task Explicit_metadata_assemblies_and_their_subscribers_are_discovered_without_execution()
    {
        using var fixture = new ExplorerFixture();
        string assembly = await fixture.EmitAssembly("namespace External {" + ExplorerFixture.Ping + "public sealed class Marker; }");
        string project = fixture.Project(ExplorerFixture.Usings + ExplorerFixture.Bootstrap.Replace(
            "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())", "o.AddHandlersFromAssemblyContaining<External.Marker>()"));
        ExplorerFixture.AddReference(project, assembly);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(project);
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerComponent ping = report.Components.Single(c => c.FullName == "External.Ping");
        Assert.True(ping.External);
        Assert.Null(ping.Project);
        Assert.Empty(ping.Locations);
        Assert.Contains(ping.Relationships, r => r.TargetType == "External.PingHandler" && r.Resolution == ExplorerResolution.Resolved);
        Assert.Contains(report.Components.Single(c => c.FullName == "External.PingHandler").Registrations, r => r.Status == ExplorerRegistrationStatus.Registered);
    }

    [Fact]
    public async Task Messages_from_binary_dependencies_are_included_when_referenced_by_source_handlers()
    {
        using var fixture = new ExplorerFixture();
        string assembly = await fixture.EmitAssembly("namespace External { public sealed record Ping : IRequest<string>; }");
        string project = fixture.Project(ExplorerFixture.Usings + ExplorerFixture.Bootstrap + """
            public sealed class LocalHandler : IRequestHandler<External.Ping,string>
            {
                public Task<string> Handle(External.Ping r,CancellationToken t) => Task.FromResult("ok");
            }
            """);
        ExplorerFixture.AddReference(project, assembly);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(project);
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerComponent message = report.Components.Single(c => c.FullName == "External.Ping");
        Assert.True(message.External);
        Assert.Equal("LocalHandler", Assert.Single(message.Relationships).TargetType);
        Assert.Equal(ExplorerResolution.Resolved, Assert.Single(message.Pipelines).Resolution);
    }

    [Fact]
    public async Task No_composition_root_keeps_source_relationships_and_registration_inferred_or_unknown()
    {
        using var fixture = new ExplorerFixture();
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(ExplorerFixture.Usings + ExplorerFixture.Ping));
        Assert.True(report.Complete);
        Assert.Equal(ExplorerResolution.Inferred, Assert.Single(report.Components.Single(c => c.Name == "Ping").Relationships).Resolution);
        Assert.Equal(ExplorerRegistrationStatus.Unknown, Assert.Single(report.Components.Single(c => c.Name == "PingHandler").Registrations).Status);
        Assert.Equal(ExplorerResolution.Unknown, Assert.Single(report.Components.Single(c => c.Name == "Ping").Pipelines).Resolution);
    }

    [Fact]
    public async Task Configured_behaviors_excluded_by_constraints_are_distinguished_from_registered_instances()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + ExplorerFixture.Bootstrap.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())",
            "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddOpenBehavior(typeof(Values<,>))") + ExplorerFixture.Ping + """
            public sealed class Values<T,R> : IPipelineBehavior<T,R> where T:notnull where R:struct
            { public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)=>next(); }
            """;
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        Assert.Empty(report.Components.Single(c => c.Name == "Ping").Pipelines.Single().Behaviors);
        Assert.Equal(ExplorerRegistrationStatus.Configured, Assert.Single(report.Components.Single(c => c.Name == "Values").Registrations).Status);
    }

    [Fact]
    public async Task Broken_source_and_unresolved_markers_are_reported_without_crashing()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + ExplorerFixture.Bootstrap.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())",
            "o.AddHandlersFromAssemblyContaining<MissingMarker>()") + ExplorerFixture.Ping + "public sealed class Broken { public MissingType Value {get;} }";
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.False(report.Complete);
        Assert.Contains(report.Components, c => c.Name == "Ping");
        Assert.Contains(report.Diagnostics, d => d.Id.StartsWith("CS", StringComparison.Ordinal));
        Assert.All(report.Components.Single(c => c.Name == "Ping").Relationships, r => Assert.Equal(ExplorerResolution.Unknown, r.Resolution));
    }

    [Fact]
    public async Task Framework_selection_is_supported_and_unscoped_multi_target_results_are_incomplete()
    {
        using var fixture = new ExplorerFixture();
        string project = fixture.Project(ExplorerFixture.Usings + ExplorerFixture.Bootstrap + ExplorerFixture.Ping);
        File.WriteAllText(project, File.ReadAllText(project).Replace("<TargetFramework>net10.0</TargetFramework>", "<TargetFrameworks>net10.0;net11.0</TargetFrameworks>"));
        Assert.False((await new ExplorerAnalyzer().AnalyzeAsync(project)).Complete);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(project, new ExplorerOptions(Framework: "net10.0"));
        Assert.True(report.Complete);
        Assert.Equal("net10.0", Assert.Single(report.Projects).Framework);
    }

    [Fact]
    public async Task Custom_notification_execution_strategy_is_discovered_and_registered()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Source.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())",
            "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).UseNotificationExecutionStrategy<BatchStrategy>()") + """
            public sealed class BatchStrategy : TrueMediator.INotificationExecutionStrategy
            {
                public Task Execute(IEnumerable<Func<CancellationToken,Task>> handlers,CancellationToken token)
                    => Task.WhenAll(handlers.Select(handler=>handler(token)));
            }
            """;
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerComponent strategy = report.Components.Single(c => c.Name == "BatchStrategy");
        Assert.Contains(ExplorerComponentKind.NotificationStrategy, strategy.Kinds);
        Assert.Equal(ExplorerRegistrationStatus.Registered, Assert.Single(strategy.Registrations).Status);
    }

    [Fact]
    public async Task Handlers_in_excluded_project_assemblies_are_not_reported_as_registered()
    {
        using var fixture = new ExplorerFixture();
        string library = fixture.Project(ExplorerFixture.Usings + "namespace Library {" + ExplorerFixture.Ping + "}", "Library");
        string app = fixture.Project(ExplorerFixture.Usings + ExplorerFixture.Bootstrap, "App", library);
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(app);
        Assert.True(report.Complete);
        ExplorerComponent handler = report.Components.Single(c => c.FullName == "Library.PingHandler");
        Assert.Equal(ExplorerRegistrationStatus.NotRegistered, Assert.Single(handler.Registrations).Status);
        ExplorerComponent request = report.Components.Single(c => c.FullName == "Library.Ping");
        Assert.Equal(ExplorerResolution.Inferred, Assert.Single(request.Relationships).Resolution);
    }

    [Fact]
    public async Task Casts_preserve_concrete_message_identity_without_bypassing_user_defined_conversions()
    {
        using var fixture = new ExplorerFixture();
        string source = ExplorerFixture.Usings + ExplorerFixture.Bootstrap + ExplorerFixture.Ping + """
            public sealed class Envelope { public static explicit operator Ping(Envelope value) => new Ping(); }
            public sealed class Entry(ISender sender)
            {
                public async Task Run(CancellationToken token)
                {
                    await sender.Send((IRequest<string>)new Ping(), token);
                    await sender.Send((Ping)new Envelope(), token);
                }
            }
            """;
        ExplorerReport report = await new ExplorerAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, ExplorerReportFormatter.Format(report, ExplorerOutputFormat.Text));
        ExplorerComponent ping = report.Components.Single(c => c.Name == "Ping");
        Assert.Equal(2, ping.Dispatches.Count);
        Assert.All(ping.Dispatches, call => Assert.Equal("Ping", call.MessageType));
    }
}

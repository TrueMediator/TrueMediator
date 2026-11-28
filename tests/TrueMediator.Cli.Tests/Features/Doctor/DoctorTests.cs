using TrueMediator.Cli.Common.Analysis;
using System.Security;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TrueMediator.Cli.Common;
using TrueMediator.Cli.Features.Doctor;
using DoctorRequest = TrueMediator.Cli.Features.Doctor.Doctor;
using TrueMediator.Contracts;
using Xunit;

namespace TrueMediator.Cli.Tests.Features.Doctor;

public sealed class DoctorTests
{
    private const string Setup = """
        using System.Reflection;
        using Microsoft.Extensions.DependencyInjection;
        using TrueMediator.Contracts;
        public static class Bootstrap
        {
            public static void Configure(IServiceCollection services)
            {
                services.AddTrueMediator(o => o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()));
            }
        }
        """;
    private const string Healthy = """
        public sealed record Ping : IRequest<string>;
        public sealed class PingHandler : IRequestHandler<Ping, string>
        {
            public Task<string> Handle(Ping request, CancellationToken cancellationToken) => Task.FromResult("pong");
        }
        public sealed class Entry(ISender sender)
        {
            public Task<string> Run(CancellationToken token) => sender.Send(new Ping(), token);
        }
        """;

    [Fact]
    public async Task Healthy_application_has_components_and_no_errors_or_warnings()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Equal("healthy", report.Health);
        Assert.Equal(1, report.Requests);
        Assert.Equal(1, report.Handlers);
        Assert.Empty(report.Findings);
        CliResult result = await new DoctorHandler().Handle(new DoctorRequest(project), default);
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.StandardError);
    }

    [Theory]
    [InlineData("public sealed record Lost : IRequest<string>;", "TM007")]
    [InlineData("public sealed class Duplicate : IRequestHandler<Ping,string> { public Task<string> Handle(Ping r,CancellationToken c)=>Task.FromResult(\"x\"); }", "TM004")]
    [InlineData("public sealed class Open<T> : IRequestHandler<Ping,string> { public Task<string> Handle(Ping r,CancellationToken c)=>Task.FromResult(\"x\"); }", "TM005")]
    [InlineData("public sealed class Bad : IRequestHandler<Ping,string> { public Bad(){} public Bad(string dependency){} public Task<string> Handle(Ping r,CancellationToken c)=>Task.FromResult(\"x\"); }", "TM003")]
    public async Task Consolidates_TrueMediator_generator_errors(string extra, string expected)
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy + extra);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.Contains(report.Findings, f => f.Id == expected && f.Severity == FindingSeverity.Error && f.Location?.Line > 0);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Equal(1, (await new DoctorHandler().Handle(new DoctorRequest(project), default)).ExitCode);
    }

    [Fact]
    public async Task Notifications_are_informational_unless_configured_as_warnings()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy + "public sealed record Notice : INotification;");
        DoctorReport normal = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.Contains(normal.Findings, f => f.Id == "TMD102" && f.Severity == FindingSeverity.Info);
        DoctorReport strict = await new DoctorAnalyzer().AnalyzeAsync(project, NotificationSeverity.Warning);
        Assert.Contains(strict.Findings, f => f.Id == "TMD102" && f.Severity == FindingSeverity.Warning);
        Assert.Equal(1, (await new DoctorHandler().Handle(new DoctorRequest(project, WarningsAsErrors: true, NotificationSeverity: NotificationSeverity.Warning), default)).ExitCode);
    }

    [Fact]
    public async Task Detects_circular_dispatch_and_missing_cancellation_without_claiming_runtime_certainty()
    {
        using var fixture = new Fixture();
        string source = Setup + """
            public sealed record A : IRequest<string>;
            public sealed record B : IRequest<string>;
            public sealed class AHandler(ISender sender) : IRequestHandler<A,string>
            {
                public Task<string> Handle(A request,CancellationToken cancellationToken) => sender.Send(new B());
            }
            public sealed class BHandler(ISender sender) : IRequestHandler<B,string>
            {
                public Task<string> Handle(B request,CancellationToken cancellationToken) => sender.Send(new A(), cancellationToken);
            }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Single(report.Findings, f => f.Id == "TMD104");
        Assert.Single(report.Findings, f => f.Id == "TMD109");
        Assert.All(report.Findings.Where(f => f.Id is "TMD104" or "TMD109"), f => Assert.Equal(FindingConfidence.Potential, f.Confidence));
    }

    [Fact]
    public async Task Follows_transitive_dependencies_and_detects_scoped_capture()
    {
        using var fixture = new Fixture();
        string source = Setup.Replace("services.AddTrueMediator", "services.AddSingleton<Outer>(); services.AddScoped<Inner>(); services.AddTrueMediator") + """
            public interface IMissing;
            public sealed class Outer(Inner inner);
            public sealed class Inner(IMissing missing);
            public sealed record Ping : IRequest<string>;
            public sealed class PingHandler(Outer outer) : IRequestHandler<Ping,string>
            {
                public Task<string> Handle(Ping request,CancellationToken cancellationToken) => Task.FromResult("ok");
            }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Contains(report.Findings, f => f.Id == "TMD110" && f.Message.Contains("PingHandler -> Outer -> Inner -> IMissing"));
        Assert.Contains(report.Findings, f => f.Id == "TMD111");
    }

    [Fact]
    public async Task Unused_handlers_missing_registration_and_behaviors_are_reported_as_potential()
    {
        using var fixture = new Fixture();
        string project = fixture.Project("using TrueMediator.Contracts;" + Healthy[..Healthy.IndexOf("public sealed class Entry", StringComparison.Ordinal)] + """
            public sealed class Behavior<TRequest,TResponse> : IPipelineBehavior<TRequest,TResponse> where TRequest : IRequest<TResponse>
            {
                public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken token) => next();
            }
            """);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.Contains(report.Findings, f => f.Id == "TMD105" && f.Confidence == FindingConfidence.Potential);
        Assert.Contains(report.Findings, f => f.Id == "TMD107");
        Assert.Contains(report.Findings, f => f.Id == "TMD108");
    }

    [Theory]
    [InlineData(".slnx")]
    [InlineData(".sln")]
    public async Task Discovers_solution_and_referenced_project_components(string extension)
    {
        using var fixture = new Fixture();
        string library = fixture.Project("using TrueMediator.Contracts; public sealed record Ping : IRequest<string>;", "Messages");
        string app = fixture.Project(Setup + Healthy[Healthy.IndexOf("public sealed class PingHandler", StringComparison.Ordinal)..], "App", library);
        string solution = Path.Combine(fixture.Folder, "App" + extension);
        File.WriteAllText(solution, extension == ".slnx"
            ? "<Solution><Folder Name=\"/src/\"><Project Path=\"App/App.csproj\" /></Folder></Solution>"
            : "Microsoft Visual Studio Solution File, Format Version 12.00\nProject(\"{00000000-0000-0000-0000-000000000000}\") = \"App\", \"App\\App.csproj\", \"{00000000-0000-0000-0000-000000000000}\"\nEndProject");
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Folder);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Equal(2, report.Projects);
        Assert.Equal(1, report.Requests);
        Assert.Equal(1, report.Handlers);
        Assert.DoesNotContain(report.Findings, f => f.Id == "TMD100");
    }

    [Fact]
    public async Task Custom_targets_are_not_executed_and_incomplete_reports_fail_CI()
    {
        using var fixture = new Fixture();
        string marker = Path.Combine(fixture.Folder, "executed.txt");
        string project = fixture.Project(Setup + Healthy);
        string xml = File.ReadAllText(project).Replace("</Project>", $"<Target Name=\"Malicious\" BeforeTargets=\"Build\"><WriteLinesToFile File=\"{SecurityElement.Escape(marker)}\" Lines=\"executed\" /></Target></Project>");
        File.WriteAllText(project, xml);
        CliResult result = await new DoctorHandler().Handle(new DoctorRequest(project, DoctorOutputFormat.Json), default);
        Assert.Equal(2, result.ExitCode);
        Assert.False(File.Exists(marker));
        using JsonDocument json = JsonDocument.Parse(result.Message);
        Assert.False(json.RootElement.GetProperty("complete").GetBoolean());
        Assert.Equal("incomplete", json.RootElement.GetProperty("health").GetString());
    }

    [Fact]
    public async Task Missing_target_and_ambiguous_discovery_are_actionable_incomplete_reports()
    {
        using var fixture = new Fixture();
        DoctorReport missing = await new DoctorAnalyzer().AnalyzeAsync(Path.Combine(fixture.Folder, "missing.csproj"));
        Assert.False(missing.Complete);
        Assert.Contains(missing.Findings, f => f.Message.Contains("does not exist"));
        fixture.Project(Setup + Healthy);
        File.WriteAllText(Path.Combine(fixture.Folder, "One.slnx"), "<Solution />");
        File.WriteAllText(Path.Combine(fixture.Folder, "Two.slnx"), "<Solution />");
        DoctorReport ambiguous = await new DoctorAnalyzer().AnalyzeAsync(fixture.Folder);
        Assert.Contains(ambiguous.Findings, f => f.Message.Contains("Multiple targets"));
    }

    [Fact]
    public async Task Malformed_source_unrestored_dependencies_and_invalid_handler_signatures_are_visible()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + "public sealed record Broken : IRequest<string>; public sealed class Wrong : IRequestHandler<Broken,string> {} invalid syntax");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><PackageReference Include=\"Missing.Package\" Version=\"1.0.0\" /></ItemGroup></Project>"));
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.False(report.Complete);
        Assert.Contains(report.Findings, f => f.Id == "TMD000" && f.Message.Contains("metadata"));
        Assert.Contains(report.Findings, f => f.Id == "TMD103");
        Assert.Contains(report.Findings, f => f.Id.StartsWith("CS", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Json_is_deterministic_and_cancellation_is_observed()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy + "public sealed record Unused : INotification;");
        var handler = new DoctorHandler();
        CliResult first = await handler.Handle(new DoctorRequest(project, DoctorOutputFormat.Json), default);
        CliResult second = await handler.Handle(new DoctorRequest(project, DoctorOutputFormat.Json), default);
        Assert.Equal(first.Message, second.Message);
        using JsonDocument json = JsonDocument.Parse(first.Message);
        Assert.Equal("potential", json.RootElement.GetProperty("findings")[0].GetProperty("confidence").GetString());
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handler.Handle(new DoctorRequest(project), cts.Token));
    }

    [Fact]
    public async Task Explicit_framework_scopes_multi_target_analysis()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy);
        File.WriteAllText(project, File.ReadAllText(project).Replace("<TargetFramework>net10.0</TargetFramework>", "<TargetFrameworks>net10.0;net11.0</TargetFrameworks>"));
        DoctorReport unscoped = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.False(unscoped.Complete);
        DoctorReport scoped = await new DoctorAnalyzer().AnalyzeAsync(project, framework: "net10.0");
        Assert.True(scoped.Complete, DoctorReportFormatter.Format(scoped, DoctorOutputFormat.Text));
        Assert.Equal("net10.0", Assert.Single(scoped.AnalyzedProjects).Framework);
        DoctorReport invalid = await new DoctorAnalyzer().AnalyzeAsync(project, framework: "net9.0");
        Assert.False(invalid.Complete);
        Assert.Contains(invalid.Findings, f => f.Message.Contains("not declared"));
    }

    [Fact]
    public async Task Detects_cycles_through_notification_subscribers()
    {
        using var fixture = new Fixture();
        string source = Setup + """
            public sealed record Ping : IRequest;
            public sealed record Notice : INotification;
            public sealed class PingHandler(IPublisher publisher) : IRequestHandler<Ping>
            {
                public Task Handle(Ping request,CancellationToken token) => publisher.Publish(new Notice(), token);
            }
            public sealed class Subscriber(ISender sender) : INotificationHandler<Notice>
            {
                public Task Handle(Notice notice,CancellationToken token) => sender.Send(new Ping(), token);
            }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Single(report.Findings, f => f.Id == "TMD109");
        Assert.Equal(1, report.Notifications);
        Assert.Equal(1, report.NotificationHandlers);
    }

    [Fact]
    public async Task Framework_services_optional_parameters_and_unrelated_send_calls_are_not_reported()
    {
        using var fixture = new Fixture();
        string source = Setup + """
            public sealed record Ping : IRequest<string>;
            public sealed class Handler(IEnumerable<IDisposable> items, IServiceProvider provider, int optional = 1) : IRequestHandler<Ping,string>
            {
                public Task<string> Handle(Ping request,CancellationToken token) => Task.FromResult("ok");
            }
            public sealed class Client { public void Send(Ping request) {} }
            public sealed class Entry(Client client) { public void Run() => client.Send(new Ping()); }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.DoesNotContain(report.Findings, f => f.Id is "TMD110" or "TMD104");
        Assert.Contains(report.Findings, f => f.Id == "TMD105");
    }

    [Fact]
    public async Task Invalid_configuration_and_invalid_behavior_are_consolidated()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())", "o.AddPipelineBehavior(typeof(string))") + Healthy);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Contains(report.Findings, f => f.Id == "TM006" && f.Confidence == FindingConfidence.Confirmed);
    }

    [Fact]
    public async Task Corrupt_dependency_metadata_is_an_incomplete_report_rather_than_a_crash()
    {
        using var fixture = new Fixture();
        string project = fixture.Project(Setup + Healthy);
        string obj = Path.Combine(Path.GetDirectoryName(project)!, "obj"); Directory.CreateDirectory(obj);
        File.WriteAllText(Path.Combine(obj, "project.assets.json"), "{}");
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(project);
        Assert.False(report.Complete);
        Assert.Contains(report.Findings, f => f.Id == "TMD000" && f.Message.Contains("could not be loaded"));
    }

    [Fact]
    public async Task Explains_behavior_generic_constraint_exclusions_without_failing_valid_configuration()
    {
        using var fixture = new Fixture();
        string source = Setup.Replace("o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())", "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddOpenBehavior(typeof(ValueBehavior<,>))") + Healthy + """
            public sealed class ValueBehavior<TRequest,TResponse> : IPipelineBehavior<TRequest,TResponse>
                where TRequest : notnull where TResponse : struct
            {
                public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken token) => next();
            }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Equal(0, report.Errors);
        Assert.Contains(report.Findings, f => f.Id == "TMD114" && f.Message.Contains("Ping") && f.Message.Contains("ValueBehavior"));
        Assert.DoesNotContain(report.Findings, f => f.Id == "TMD108");
    }

    [Fact]
    public async Task Missing_handler_registration_scope_is_identified_across_projects()
    {
        using var fixture = new Fixture();
        string library = fixture.Project("using TrueMediator.Contracts; public sealed record External : IRequest; public sealed class ExternalHandler : IRequestHandler<External> { public Task Handle(External r,CancellationToken t)=>Task.CompletedTask; }", "Library");
        string app = fixture.Project(Setup + Healthy, "App", library);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(app);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.Contains(report.Findings, f => f.Id == "TMD106" && f.Message.Contains("ExternalHandler"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(app)!, "App.cs"), (Setup + Healthy).Replace(
            "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())", "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddHandlersFromAssemblyContaining<External>()"));
        DoctorReport registered = await new DoctorAnalyzer().AnalyzeAsync(app);
        Assert.DoesNotContain(registered.Findings, f => f.Id == "TMD106");
    }

    [Fact]
    public async Task Dependency_cycles_and_conflicting_lifetimes_are_explained()
    {
        using var fixture = new Fixture();
        string source = Setup.Replace("services.AddTrueMediator", "services.AddSingleton<A>(); services.AddScoped<A>(); services.AddTransient<B>(); services.AddTrueMediator") + """
            public sealed class A(B b);
            public sealed class B(A a);
            public sealed record Ping : IRequest;
            public sealed class Handler(A dependency) : IRequestHandler<Ping>
            {
                public Task Handle(Ping request,CancellationToken token)=>Task.CompletedTask;
            }
            """;
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(fixture.Project(source));
        Assert.Contains(report.Findings, f => f.Id == "TMD112");
        Assert.Contains(report.Findings, f => f.Id == "TMD113" && f.Message.Contains("Handler -> A -> B -> A"));
    }

    [Fact]
    public async Task Root_references_take_precedence_over_older_transitive_assembly_versions()
    {
        using var fixture = new Fixture();
        string one = Path.Combine(fixture.Folder, "old.dll");
        string two = Path.Combine(fixture.Folder, "new.dll");
        EmitVersion(one, 1); EmitVersion(two, 2);
        string library = fixture.Project("public sealed class UsesDependency { public Package.Dependency Value {get;} = new(); }", "Library");
        AddReference(library, one);
        string app = fixture.Project(Setup + Healthy, "App", library);
        AddReference(app, two);
        DoctorReport report = await new DoctorAnalyzer().AnalyzeAsync(app);
        Assert.True(report.Complete, DoctorReportFormatter.Format(report, DoctorOutputFormat.Text));
        Assert.DoesNotContain(report.Findings, f => f.Id == "CS0433");

        static void EmitVersion(string file, int version)
        {
            CSharpCompilation compilation = CSharpCompilation.Create("SharedDependency",
                [CSharpSyntaxTree.ParseText($"[assembly:System.Reflection.AssemblyVersion(\"{version}.0.0.0\")] namespace Package {{ public sealed class Dependency {{}} }}")],
                [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.True(compilation.Emit(file).Success);
        }
        static void AddReference(string project, string assembly)
        {
            File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
                $"<ItemGroup><Reference Include=\"SharedDependency\"><HintPath>{SecurityElement.Escape(assembly)}</HintPath></Reference></ItemGroup></Project>"));
        }
    }

    private sealed class Fixture : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "truemediator-doctor-tests", Guid.NewGuid().ToString("N"));
        public Fixture() => Directory.CreateDirectory(Folder);
        public string Project(string source, string name = "App", string? reference = null)
        {
            string directory = Path.Combine(Folder, name); Directory.CreateDirectory(directory);
            string[] assemblies = [typeof(IRequest).Assembly.Location, typeof(TrueMediator.Mediator).Assembly.Location,
                typeof(IServiceCollection).Assembly.Location, typeof(ServiceCollection).Assembly.Location];
            string refs = string.Join("", assemblies.Select(a => $"<Reference Include=\"{Path.GetFileNameWithoutExtension(a)}\"><HintPath>{SecurityElement.Escape(a)}</HintPath></Reference>"));
            if (reference != null) refs += $"<ProjectReference Include=\"{SecurityElement.Escape(reference)}\" />";
            string project = Path.Combine(directory, name + ".csproj");
            File.WriteAllText(project, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup><ItemGroup>{refs}</ItemGroup></Project>");
            File.WriteAllText(Path.Combine(directory, "App.cs"), source);
            return project;
        }
        public void Dispose() => Directory.Delete(Folder, true);
    }
}

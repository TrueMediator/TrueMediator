using System.Text.Json;
using TrueMediator.Cli.Features.Pipeline;
using PipelineRequest = TrueMediator.Cli.Features.Pipeline.Pipeline;
using Xunit;

namespace TrueMediator.Cli.Tests.Features.Pipeline;

public sealed class PipelineTests
{
    [Fact]
    public async Task Displays_generated_behavior_order_handler_and_reverse_response_path()
    {
        using var fixture = new PipelineFixture();
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(PipelineFixture.Source), "Ping");
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineInspection pipeline = Assert.Single(report.Pipelines);
        Assert.Equal(PipelineOrderEvidence.SourceGenerated, pipeline.OrderEvidence);
        Assert.False(report.RuntimeVerified);
        Assert.False(pipeline.RuntimeVerified);
        Assert.Equal("App.PingHandler", pipeline.Handler?.Type);
        Assert.Equal(["App.Ping", "App.Outer<App.Ping, string>", "App.Inner<App.Ping, string>", "App.PingHandler"], pipeline.RequestPath.Select(s => s.Type));
        Assert.Equal(["App.PingHandler", "App.Inner<App.Ping, string>", "App.Outer<App.Ping, string>", "string"], pipeline.ResponsePath.Select(s => s.Type));
        Assert.Equal([1], pipeline.Behaviors.Single(b => b.Type.StartsWith("App.Outer<", StringComparison.Ordinal)).Positions);
        Assert.True(pipeline.Handler?.Location?.Line > 0);
    }

    [Fact]
    public async Task Explains_constraints_closed_shape_mismatches_and_unregistered_behaviors()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace(PipelineFixture.Configuration, PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Values<,>)).AddPipelineBehavior(typeof(Fixed))")
            .Replace("public sealed class Outer", "public sealed class Fixed : IPipelineBehavior<Count,int> { public Task<int> Handle(Count r,RequestHandlerDelegate<int> next,CancellationToken t)=>next(); } public sealed class Outer");
        string project = fixture.Project(source);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project, "Ping");
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineInspection pipeline = Assert.Single(report.Pipelines);
        PipelineBehaviorAssessment values = pipeline.Behaviors.Single(b => b.Type.StartsWith("App.Values<", StringComparison.Ordinal));
        Assert.Equal(PipelineBehaviorStatus.Excluded, values.Status);
        Assert.Contains(values.ConstraintIssues, issue => issue.StartsWith("CS0453", StringComparison.Ordinal));
        Assert.Equal(PipelineBehaviorStatus.Excluded, pipeline.Behaviors.Single(b => b.Type == "App.Fixed").Status);
        PipelineReport count = await new PipelineAnalyzer().AnalyzeAsync(project, "Count");
        Assert.Equal(PipelineBehaviorStatus.Included, Assert.Single(count.Pipelines).Behaviors.Single(b => b.Type.StartsWith("App.Values<", StringComparison.Ordinal)).Status);
        PipelineReport normal = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(PipelineFixture.Source, "Unconfigured"), "Ping");
        Assert.Contains(normal.Diagnostics, d => d.Id == "TMP001");
        Assert.Equal(PipelineBehaviorStatus.NotRegistered, Assert.Single(normal.Pipelines).Behaviors.Single(b => b.Type.StartsWith("App.Values<", StringComparison.Ordinal)).Status);
    }

    [Fact]
    public async Task Supports_void_and_stream_pipelines_without_mixing_behavior_kinds()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source.Replace(PipelineFixture.Configuration,
            PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Values<,>)).AddStreamPipelineBehavior(typeof(StreamTrace<,>))"));
        PipelineReport stream = await new PipelineAnalyzer().AnalyzeAsync(project, "Numbers");
        Assert.True(stream.Complete, PipelineReportFormatter.Format(stream, PipelineOutputFormat.Text));
        PipelineInspection pipeline = Assert.Single(stream.Pipelines);
        Assert.True(pipeline.IsStream);
        Assert.Equal("App.NumberHandler", pipeline.Handler?.Type);
        Assert.Equal(PipelineBehaviorStatus.Included, pipeline.Behaviors.Single(b => b.Type.StartsWith("App.StreamTrace<", StringComparison.Ordinal)).Status);
        Assert.Equal(PipelineBehaviorStatus.Excluded, pipeline.Behaviors.Single(b => b.Type.StartsWith("App.Outer<", StringComparison.Ordinal)).Status);
        Assert.Equal("stream-to-caller", pipeline.ResponsePath[^1].Kind);
        PipelineReport command = await new PipelineAnalyzer().AnalyzeAsync(project, "Save");
        Assert.True(command.Complete);
        Assert.True(Assert.Single(command.Pipelines).ReturnsVoid);
        Assert.Null(command.Pipelines[0].ResponseType);
        Assert.Contains(command.Pipelines[0].RequestPath, s => s.Type.Contains("TrueMediator.Contracts.Unit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Detects_repeated_behavior_registrations_without_collapsing_execution_positions()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source.Replace(PipelineFixture.Configuration,
            PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Outer<,>))"));
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project, "Ping");
        Assert.True(report.Complete);
        PipelineBehaviorAssessment outer = Assert.Single(report.Pipelines).Behaviors.Single(b => b.Type.StartsWith("App.Outer<", StringComparison.Ordinal));
        Assert.True(outer.PotentialDuplicate);
        Assert.Equal([1, 3], outer.Positions);
        Assert.Contains(report.Diagnostics, d => d.Id == "TMP002");
        string diagram = PipelineReportFormatter.Format(report, PipelineOutputFormat.Mermaid);
        Assert.Contains("p0_s1", diagram);
        Assert.Contains("p0_s3", diagram);
        Assert.Contains("response", diagram);
    }

    [Fact]
    public async Task Detects_conditional_short_circuit_and_source_visible_exception_relationships()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace(PipelineFixture.Configuration, PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Cache<,>))")
            .Replace("public sealed class Outer", """
                public sealed class Cache<T,R> : IPipelineBehavior<T,R> where T:notnull
                {
                    public async Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token)
                    {
                        if (request is Ping { Cached:true }) return (R)(object)"cached";
                        try { return await next(); }
                        catch (InvalidOperationException) when (!token.IsCancellationRequested) { throw; }
                        catch (Exception) { return default!; }
                        finally { GC.KeepAlive(request); }
                    }
                }
                public sealed class Outer
                """);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), "Ping", new PipelineOptions(Behavior: "Cache"));
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineBehaviorFlow flow = Assert.Single(report.Behaviors).Flow;
        Assert.True(flow.SourceAvailable);
        Assert.True(flow.Conditional);
        Assert.True(flow.PotentialShortCircuit);
        Assert.Contains(flow.Conditions, c => c.Kind == "if" && c.PotentialEarlyExit && c.Location?.Line > 0);
        Assert.Contains(flow.Exceptions, e => e.ExceptionType == "System.InvalidOperationException" && e.Filter != null && e.Coverage == PipelineExceptionCoverage.AwaitedCompletion && e.Actions.Contains("rethrow"));
        Assert.Contains(flow.Exceptions, e => e.ExceptionType == "System.Exception" && e.Actions.Any(a => a.Contains("fallback", StringComparison.Ordinal)));
        Assert.Contains(flow.Exceptions, e => e.Kind == "finally");
    }

    [Fact]
    public async Task Unawaited_continuation_is_not_claimed_to_protect_async_completion()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace("public sealed class Outer", """
            public sealed class Guard<T,R> : IPipelineBehavior<T,R> where T:notnull
            {
                public Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token)
                { try { return next(); } catch (Exception) { throw; } }
            }
            public sealed class Outer
            """);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), options: new PipelineOptions(Behavior: "Guard"));
        Assert.Equal(PipelineExceptionCoverage.UnawaitedContinuation, Assert.Single(Assert.Single(report.Behaviors).Flow.Exceptions).Coverage);
        Assert.Contains("Async failures may escape", PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
    }

    [Fact]
    public async Task Delegated_continuations_are_unknown_and_absent_continuations_are_flagged()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace("public sealed class Outer", """
            public sealed class Delegate<T,R> : IPipelineBehavior<T,R> where T:notnull
            {
                public Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token)=>Execute(next);
                private Task<R> Execute(RequestHandlerDelegate<R> continuation)=>continuation();
            }
            public sealed class Stop<T,R> : IPipelineBehavior<T,R> where T:notnull
            {
                public Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token)=>Task.FromResult(default(R)!);
            }
            public sealed class Outer
            """);
        string project = fixture.Project(source);
        PipelineReport delegated = await new PipelineAnalyzer().AnalyzeAsync(project, options: new PipelineOptions(Behavior: "Delegate"));
        Assert.Equal(PipelineContinuationUse.Delegated, Assert.Single(delegated.Behaviors).Flow.ContinuationUse);
        Assert.Null(delegated.Behaviors[0].Flow.PotentialShortCircuit);
        Assert.False(delegated.BehaviorFlowComplete);
        PipelineReport stopped = await new PipelineAnalyzer().AnalyzeAsync(project, options: new PipelineOptions(Behavior: "Stop"));
        Assert.Equal(PipelineContinuationUse.None, Assert.Single(stopped.Behaviors).Flow.ContinuationUse);
        Assert.True(stopped.Behaviors[0].Flow.PotentialShortCircuit);
    }

    [Fact]
    public async Task Metadata_only_behavior_has_known_order_but_explicitly_unknown_source_flow()
    {
        using var fixture = new PipelineFixture();
        string assembly = await fixture.EmitAssembly("public sealed class External<T,R> : IPipelineBehavior<T,R> where T:notnull { public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken token)=>next(); }");
        string project = fixture.Project(PipelineFixture.Source.Replace(PipelineFixture.Configuration, PipelineFixture.Configuration + ".AddOpenBehavior(typeof(External<,>))"));
        PipelineFixture.AddReference(project, assembly);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project, "Ping", new PipelineOptions(Behavior: "External"));
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        Assert.False(report.BehaviorFlowComplete);
        Assert.False(Assert.Single(report.Behaviors).Flow.SourceAvailable);
        Assert.Equal(PipelineContinuationUse.Unknown, report.Behaviors[0].Flow.ContinuationUse);
        Assert.Equal(PipelineBehaviorStatus.Included, Assert.Single(Assert.Single(report.Pipelines).Behaviors).Status);
    }

    [Fact]
    public async Task Missing_or_invalid_composition_roots_do_not_produce_verified_empty_pipelines()
    {
        using var fixture = new PipelineFixture();
        string missing = fixture.Project(PipelineFixture.Usings + "namespace App {" + PipelineFixture.Members + "}", "Missing");
        PipelineReport unknown = await new PipelineAnalyzer().AnalyzeAsync(missing, "Ping");
        Assert.True(unknown.InputsComplete);
        Assert.False(unknown.Complete);
        Assert.Equal(PipelineOrderEvidence.Unknown, Assert.Single(unknown.Pipelines).OrderEvidence);
        string duplicate = fixture.Project(PipelineFixture.Source.Replace("public sealed class Outer", "public sealed class Other : IRequestHandler<Ping,string> {public Task<string> Handle(Ping r,CancellationToken t)=>Task.FromResult(\"other\");} public sealed class Outer"), "Duplicate");
        PipelineReport invalid = await new PipelineAnalyzer().AnalyzeAsync(duplicate, "Ping");
        Assert.True(invalid.InputsComplete);
        Assert.False(invalid.Complete);
        Assert.Equal(PipelineOrderEvidence.InferredFromConfiguration, Assert.Single(invalid.Pipelines).OrderEvidence);
        Assert.Null(invalid.Pipelines[0].Handler);
        Assert.StartsWith("App.Outer<", invalid.Pipelines[0].RequestPath[1].Type);
        Assert.StartsWith("App.Inner<", invalid.Pipelines[0].RequestPath[2].Type);
        Assert.Equal(2, invalid.Pipelines[0].HandlerCandidates.Count);
        Assert.Contains(invalid.Diagnostics, d => d.Id == "TM004");
        Assert.Equal(2, (await new PipelineHandler().Handle(new PipelineRequest(duplicate, "Ping"), default)).ExitCode);
    }

    [Fact]
    public async Task Selection_errors_and_json_reports_have_predictable_exit_codes()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source);
        var handler = new PipelineHandler();
        var options = new PipelineOptions(Format: PipelineOutputFormat.Json);
        var success = await handler.Handle(new PipelineRequest(project, "Ping", options), default);
        Assert.Equal(0, success.ExitCode);
        Assert.False(success.StandardError);
        using JsonDocument json = JsonDocument.Parse(success.Message);
        Assert.False(json.RootElement.GetProperty("runtimeVerified").GetBoolean());
        Assert.Equal("sourceGenerated", json.RootElement.GetProperty("pipelines")[0].GetProperty("orderEvidence").GetString());
        Assert.Equal(success.Message, (await handler.Handle(new PipelineRequest(project, "Ping", options), default)).Message);
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, "Missing", options), default)).ExitCode);
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, Options: options with { Behavior = "Missing" }), default)).ExitCode);
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, " "), default)).ExitCode);
        Assert.Equal(2, (await handler.Handle(new PipelineRequest(Path.Combine(fixture.Folder, "missing.csproj"), "Ping", options), default)).ExitCode);
    }

    [Fact]
    public async Task Project_filter_keeps_independent_application_pipeline_orders_separate()
    {
        using var fixture = new PipelineFixture();
        string messages = fixture.Project(PipelineFixture.Usings + "public sealed record Shared : IRequest<string>;", "Messages");
        string handler = "public sealed class Handler : IRequestHandler<Shared,string> {public Task<string> Handle(Shared r,CancellationToken t)=>Task.FromResult(\"ok\");}";
        string bootstrap = PipelineFixture.Bootstrap.Replace(".AddOpenBehavior(typeof(Outer<,>)).AddOpenBehavior(typeof(Inner<,>))", "");
        string one = fixture.Project(PipelineFixture.Usings + "namespace One {" + bootstrap + handler + "}", "One", messages);
        string two = fixture.Project(PipelineFixture.Usings + "namespace Two {" + bootstrap + handler + "}", "Two", messages);
        string solution = fixture.Solution(one, two);
        PipelineReport both = await new PipelineAnalyzer().AnalyzeAsync(solution, "Shared");
        Assert.True(both.Complete, PipelineReportFormatter.Format(both, PipelineOutputFormat.Text));
        Assert.Equal(2, both.Pipelines.Count);
        Assert.Equal(2, both.Pipelines.Select(p => p.Handler?.Type).Distinct().Count());
        PipelineReport selected = await new PipelineAnalyzer().AnalyzeAsync(solution, "Shared", new PipelineOptions(Project: "One"));
        Assert.True(selected.Complete);
        Assert.Equal("One.Handler", Assert.Single(selected.Pipelines).Handler?.Type);
    }

    [Fact]
    public async Task Cancellation_and_custom_build_inputs_are_handled_without_executing_target_tasks()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PipelineAnalyzer().AnalyzeAsync(project, cancellationToken: cts.Token));
        string marker = Path.Combine(fixture.Folder, "executed.txt");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"<Target Name=\"Custom\" BeforeTargets=\"Build\"><WriteLinesToFile File=\"{marker}\" Lines=\"executed\" /></Target></Project>"));
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project, "Ping");
        Assert.False(report.InputsComplete);
        Assert.False(report.Complete);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task Closed_generic_requests_are_dispatchable_and_open_templates_remain_explicit()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Usings + PipelineFixture.Bootstrap + """
            public sealed record Generic<T> : IRequest<T>;
            public sealed class IntHandler : IRequestHandler<Generic<int>,int>
            { public Task<int> Handle(Generic<int> r,CancellationToken t)=>Task.FromResult(1); }
            public sealed class Outer<T,R> : IPipelineBehavior<T,R> where T:notnull
            { public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)=>next(); }
            public sealed class Inner<T,R> : IPipelineBehavior<T,R> where T:notnull
            { public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)=>next(); }
            """;
        string project = fixture.Project(source);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project, "Generic<int>");
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        Assert.False(Assert.Single(report.RequestCandidates).OpenGeneric);
        Assert.Equal("IntHandler", Assert.Single(report.Pipelines).Handler?.Type);
        PipelineReport all = await new PipelineAnalyzer().AnalyzeAsync(project);
        Assert.True(all.Complete);
        Assert.Single(all.Pipelines);
        PipelineReport open = await new PipelineAnalyzer().AnalyzeAsync(project, "Generic<T>");
        Assert.False(open.Complete);
        Assert.True(Assert.Single(open.RequestCandidates).OpenGeneric);
    }

    [Fact]
    public async Task Nullable_responses_explain_non_nullable_generic_constraint_exclusions()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace("IRequest<string>", "IRequest<string?>").Replace("IRequestHandler<Ping,string>", "IRequestHandler<Ping,string?>")
            .Replace(PipelineFixture.Configuration, PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Reference<,>))")
            .Replace("public sealed class Outer", "public sealed class Reference<T,R> : IPipelineBehavior<T,R> where T:notnull where R:class {public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)=>next();} public sealed class Outer");
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), "Ping");
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineBehaviorAssessment reference = Assert.Single(report.Pipelines).Behaviors.Single(b => b.Type.StartsWith("App.Reference<", StringComparison.Ordinal));
        Assert.Equal(PipelineBehaviorStatus.Excluded, reference.Status);
        Assert.NotEmpty(reference.ConstraintIssues);
    }

    [Fact]
    public async Task Ambiguous_selectors_require_refinement_and_ids_select_exactly()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source);
        var handler = new PipelineHandler();
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, "App"), default)).ExitCode);
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, Options: new PipelineOptions(Behavior: "r")), default)).ExitCode);
        PipelineReport first = await new PipelineAnalyzer().AnalyzeAsync(project, "App.Ping");
        PipelineReport byId = await new PipelineAnalyzer().AnalyzeAsync(project, first.RequestCandidates.Single().Id);
        Assert.Equal(PipelineSelection.Single, byId.RequestSelection);
        Assert.Single(byId.Pipelines);
        Assert.Equal(1, (await handler.Handle(new PipelineRequest(project, "Ping", new PipelineOptions(Project: "NotAProject")), default)).ExitCode);
    }

    [Fact]
    public async Task Framework_selection_and_mermaid_label_escaping_are_explicit()
    {
        using var fixture = new PipelineFixture();
        string project = fixture.Project(PipelineFixture.Source);
        File.WriteAllText(project, File.ReadAllText(project).Replace("<TargetFramework>net10.0</TargetFramework>", "<TargetFrameworks>net10.0;net11.0</TargetFrameworks>"));
        Assert.False((await new PipelineAnalyzer().AnalyzeAsync(project, "Ping")).InputsComplete);
        PipelineReport selected = await new PipelineAnalyzer().AnalyzeAsync(project, "Ping", new PipelineOptions(Framework: "net10.0"));
        Assert.True(selected.Complete);
        string mermaid = PipelineReportFormatter.Format(selected with { Pipelines = [selected.Pipelines[0] with { Project = "web\"]\nINJECT[\"<bad>&" }] }, PipelineOutputFormat.Mermaid);
        Assert.Contains("&quot;", mermaid);
        Assert.Contains("&lt;bad&gt;&amp;", mermaid);
        Assert.DoesNotContain("\nINJECT", mermaid);
    }
    [Fact]
    public async Task Dual_request_and_stream_behaviors_have_separate_Handle_flow()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace(PipelineFixture.Configuration,
            PipelineFixture.Configuration + ".AddOpenBehavior(typeof(Dual<,>)).AddStreamPipelineBehavior(typeof(Dual<,>))")
            .Replace("public sealed class Outer", """
                public sealed class Dual<T,R> : IPipelineBehavior<T,R>, IStreamPipelineBehavior<T,R> where T:notnull
                {
                    public Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)=>next();
                    public IAsyncEnumerable<R> Handle(T r,StreamHandlerDelegate<R> next,CancellationToken t)
                    {
                        if (t.IsCancellationRequested) return Empty();
                        return next();
                    }
                    private static IAsyncEnumerable<R> Empty()=>throw new NotImplementedException();
                }
                public sealed class Outer
                """);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), options: new PipelineOptions(Behavior: "Dual"));
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineBehaviorDetail detail = Assert.Single(report.Behaviors);
        Assert.False(detail.Flow.Conditional);
        Assert.NotNull(detail.StreamFlow);
        Assert.True(detail.StreamFlow.Conditional);
        Assert.True(detail.StreamFlow.PotentialShortCircuit);
        Assert.All(report.Pipelines, p => Assert.Equal(PipelineBehaviorStatus.Included, Assert.Single(p.Behaviors).Status));
    }

    [Fact]
    public async Task Streaming_finally_tracks_enumeration_without_claiming_the_collection_expression_is_guarded()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace(PipelineFixture.Configuration,
            PipelineFixture.Configuration + ".AddStreamPipelineBehavior(typeof(Enumerate<,>))")
            .Replace("public sealed class Outer", """
                public sealed class Enumerate<T,R> : IStreamPipelineBehavior<T,R> where T:notnull
                {
                    public async IAsyncEnumerable<R> Handle(T r,StreamHandlerDelegate<R> next,
                        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken t)
                    {
                        try { await foreach (R value in next()) yield return value; }
                        finally { GC.KeepAlive(r); }
                    }
                }
                public sealed class Outer
                """);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), "Numbers", new PipelineOptions(Behavior: "Enumerate"));
        Assert.True(report.Complete, PipelineReportFormatter.Format(report, PipelineOutputFormat.Text));
        PipelineBehaviorFlow flow = Assert.Single(report.Behaviors).Flow;
        Assert.Equal(PipelineExceptionCoverage.AsyncEnumeration, Assert.Single(flow.Exceptions).Coverage);
        Assert.False(Assert.Single(flow.Conditions).GuardsContinuation);
        Assert.False(flow.PotentialShortCircuit);
    }

    [Fact]
    public async Task Invalid_configuration_without_requests_is_not_reported_as_a_complete_empty_pipeline()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Usings + PipelineFixture.Bootstrap.Replace(PipelineFixture.Configuration, "o.AddPipelineBehavior(typeof(string))");
        string project = fixture.Project(source);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(project);
        Assert.True(report.InputsComplete);
        Assert.Empty(report.Pipelines);
        Assert.False(report.Complete);
        Assert.Contains(report.Diagnostics, diagnostic => diagnostic.Id == "TM006");
        Assert.Equal(2, (await new PipelineHandler().Handle(new PipelineRequest(project), default)).ExitCode);
    }
    [Fact]
    public async Task Conditional_retry_does_not_imply_the_initial_continuation_can_be_skipped()
    {
        using var fixture = new PipelineFixture();
        string source = PipelineFixture.Source.Replace("public sealed class Outer", """
            public sealed class Retry<T,R> : IPipelineBehavior<T,R> where T:notnull
            {
                public async Task<R> Handle(T r,RequestHandlerDelegate<R> next,CancellationToken t)
                {
                    try { return await next(); }
                    catch (InvalidOperationException) { return await next(); }
                }
            }
            public sealed class Outer
            """);
        PipelineReport report = await new PipelineAnalyzer().AnalyzeAsync(fixture.Project(source), "Ping", new PipelineOptions(Behavior: "Retry"));
        Assert.True(report.Complete);
        PipelineBehaviorFlow flow = Assert.Single(report.Behaviors).Flow;
        Assert.True(flow.Conditional);
        Assert.False(flow.PotentialShortCircuit);
    }

}

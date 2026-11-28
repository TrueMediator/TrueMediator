using System.Security;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using TrueMediator.Cli.Common.Analysis;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Tests.Features.Pipeline;

internal sealed class PipelineFixture : IDisposable
{
    internal const string Usings = """
        using System.Reflection;
        using Microsoft.Extensions.DependencyInjection;
        using TrueMediator.Contracts;
        """;
    internal const string Configuration = "o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddOpenBehavior(typeof(Outer<,>)).AddOpenBehavior(typeof(Inner<,>))";
    internal const string Bootstrap = """
        public static class Bootstrap
        {
            public static void Configure(IServiceCollection services)
            {
                services.AddTrueMediator(o => o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()).AddOpenBehavior(typeof(Outer<,>)).AddOpenBehavior(typeof(Inner<,>)));
            }
        }
        """;
    internal const string Members = """
        public sealed record Ping(bool Cached = false) : IRequest<string>;
        public sealed class PingHandler : IRequestHandler<Ping,string>
        {
            public Task<string> Handle(Ping request,CancellationToken token) => Task.FromResult("pong");
        }
        public sealed record Count : IQuery<int>;
        public sealed class CountHandler : IRequestHandler<Count,int>
        {
            public Task<int> Handle(Count request,CancellationToken token) => Task.FromResult(1);
        }
        public sealed record Save : ICommand;
        public sealed class SaveHandler : IRequestHandler<Save>
        {
            public Task Handle(Save request,CancellationToken token) => Task.CompletedTask;
        }
        public sealed record Numbers : IStreamRequest<int>;
        public sealed class NumberHandler : IStreamRequestHandler<Numbers,int>
        {
            public IAsyncEnumerable<int> Handle(Numbers request,CancellationToken token) => throw new NotImplementedException();
        }
        public sealed class Outer<T,R> : IPipelineBehavior<T,R> where T:notnull
        {
            public async Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token) => await next();
        }
        public sealed class Inner<T,R> : IPipelineBehavior<T,R> where T:notnull
        {
            public Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token) => next();
        }
        public sealed class Values<T,R> : IPipelineBehavior<T,R> where T:notnull where R:struct
        {
            public Task<R> Handle(T request,RequestHandlerDelegate<R> next,CancellationToken token) => next();
        }
        public sealed class StreamTrace<T,R> : IStreamPipelineBehavior<T,R> where T:notnull
        {
            public IAsyncEnumerable<R> Handle(T request,StreamHandlerDelegate<R> next,CancellationToken token) => next();
        }
        """;
    internal const string Source = Usings + "namespace App {" + Bootstrap + Members + "}";
    internal string Folder { get; } = Path.Combine(Path.GetTempPath(), "truemediator-pipeline-tests", Guid.NewGuid().ToString("N"));
    internal PipelineFixture() => Directory.CreateDirectory(Folder);

    internal string Project(string source, string name = "App", params string[] references)
    {
        string directory = Path.Combine(Folder, name); Directory.CreateDirectory(directory);
        string[] assemblies = [typeof(IRequest).Assembly.Location, typeof(TrueMediator.Mediator).Assembly.Location,
            typeof(IServiceCollection).Assembly.Location, typeof(ServiceCollection).Assembly.Location];
        string refs = string.Join("", assemblies.Select(a => $"<Reference Include=\"{Path.GetFileNameWithoutExtension(a)}\"><HintPath>{SecurityElement.Escape(a)}</HintPath></Reference>"));
        refs += string.Join("", references.Select(p => $"<ProjectReference Include=\"{SecurityElement.Escape(p)}\" />"));
        string project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup>{refs}</ItemGroup></Project>");
        File.WriteAllText(Path.Combine(directory, "App.cs"), source);
        return project;
    }
    internal string Solution(params string[] projects)
    {
        string solution = Path.Combine(Folder, "Application.slnx");
        File.WriteAllText(solution, "<Solution>" + string.Join("", projects.Select(p => $"<Project Path=\"{SecurityElement.Escape(p)}\" />")) + "</Solution>");
        return solution;
    }
    internal async Task<string> EmitAssembly(string source)
    {
        string file = Path.Combine(Folder, "ExternalBehaviors.dll");
        string project = Project(Usings + source, "ExternalBehaviors");
        var diagnostics = new List<AnalysisDiagnostic>();
        var loader = new ProjectLoader(diagnostics.Add);
        await loader.LoadAsync(project, default);
        if (!loader.Complete) throw new InvalidOperationException(string.Join('\n', diagnostics));
        var result = loader.Projects.Single().Compilation.Emit(file);
        if (!result.Success) throw new InvalidOperationException(string.Join('\n', result.Diagnostics));
        return file;
    }
    internal static void AddReference(string project, string assembly)
        => File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
            $"<ItemGroup><Reference Include=\"ExternalBehaviors\"><HintPath>{SecurityElement.Escape(assembly)}</HintPath></Reference></ItemGroup></Project>"));
    public void Dispose() => Directory.Delete(Folder, true);
}

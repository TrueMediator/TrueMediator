using System.Security;
using Microsoft.Extensions.DependencyInjection;
using TrueMediator.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Tests.Features.Explorer;

internal sealed class ExplorerFixture : IDisposable
{
    internal const string Usings = """
        using System.Reflection;
        using Microsoft.Extensions.DependencyInjection;
        using TrueMediator.Contracts;
        """;
    internal const string Bootstrap = """
        public static class Bootstrap
        {
            public static void Configure(IServiceCollection services)
            {
                services.AddTrueMediator(o => o.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())) ;
            }
        }
        """;
    internal const string Ping = """
        public sealed record Ping : IRequest<string>;
        public sealed class PingHandler : IRequestHandler<Ping,string>
        {
            public Task<string> Handle(Ping request,CancellationToken token) => Task.FromResult("pong");
        }
        """;
    internal const string Source = Usings + "namespace Orders {" + Bootstrap + Ping + """
        public sealed record Save : ICommand;
        public sealed class SaveHandler : IRequestHandler<Save>
        {
            public Task Handle(Save request,CancellationToken token) => Task.CompletedTask;
        }
        public sealed record Count : IQuery<int>;
        public sealed class CountHandler : IRequestHandler<Count,int>
        {
            public Task<int> Handle(Count request,CancellationToken token) => Task.FromResult(1);
        }
        public sealed record Notice : INotification;
        public sealed class Audit : INotificationHandler<Notice>
        {
            public Task Handle(Notice notice,CancellationToken token) => Task.CompletedTask;
        }
        public sealed class Email : INotificationHandler<Notice>
        {
            public Task Handle(Notice notice,CancellationToken token) => Task.CompletedTask;
        }
        public sealed record Numbers : IStreamRequest<int>;
        public sealed class NumberHandler : IStreamRequestHandler<Numbers,int>
        {
            public IAsyncEnumerable<int> Handle(Numbers request,CancellationToken token) => throw new NotImplementedException();
        }
        public sealed class Trace<T,R> : IPipelineBehavior<T,R> where T:notnull
        {
            public Task<R> Handle(T request, RequestHandlerDelegate<R> next,CancellationToken token) => next();
        }
        public sealed class Values<T,R> : IPipelineBehavior<T,R> where T:notnull where R:struct
        {
            public Task<R> Handle(T request, RequestHandlerDelegate<R> next,CancellationToken token) => next();
        }
        public sealed class StreamTrace<T,R> : IStreamPipelineBehavior<T,R> where T:notnull
        {
            public IAsyncEnumerable<R> Handle(T request, StreamHandlerDelegate<R> next,CancellationToken token) => next();
        }
        public sealed class Entry(ISender sender,IPublisher publisher)
        {
            public async Task Run(CancellationToken token)
            {
                await sender.Send(new Ping(),token);
                await sender.Send(new Save(),token);
                await publisher.Publish(new Notice(),token);
                await foreach (int value in sender.CreateStream(new Numbers(),token)) { }
            }
        }
        }
        """;

    internal string Folder { get; } = Path.Combine(Path.GetTempPath(), "truemediator-explorer-tests", Guid.NewGuid().ToString("N"));
    internal ExplorerFixture() => Directory.CreateDirectory(Folder);

    internal string Project(string source, string name = "App", params string[] references)
    {
        string directory = Path.Combine(Folder, name); Directory.CreateDirectory(directory);
        string[] assemblies = [typeof(IRequest).Assembly.Location, typeof(TrueMediator.Mediator).Assembly.Location,
            typeof(IServiceCollection).Assembly.Location, typeof(ServiceCollection).Assembly.Location];
        string refs = string.Join("", assemblies.Select(a => $"<Reference Include=\"{Path.GetFileNameWithoutExtension(a)}\"><HintPath>{SecurityElement.Escape(a)}</HintPath></Reference>"));
        refs += string.Join("", references.Select(p => $"<ProjectReference Include=\"{SecurityElement.Escape(p)}\" />"));
        string project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup><ItemGroup>{refs}</ItemGroup></Project>");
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
        string file = Path.Combine(Folder, "ExternalComponents.dll");
        string project = Project(Usings + source, "ExternalComponents");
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
            $"<ItemGroup><Reference Include=\"ExternalComponents\"><HintPath>{SecurityElement.Escape(assembly)}</HintPath></Reference></ItemGroup></Project>"));

    public void Dispose() => Directory.Delete(Folder, true);
}

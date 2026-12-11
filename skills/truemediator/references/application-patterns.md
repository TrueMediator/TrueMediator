# Application patterns

## Registration and contracts

The `TrueMediator` NuGet package includes the generator and references `TrueMediator.Contracts`. Contracts-only projects may reference `TrueMediator.Contracts`; install the full package where generated registration is compiled. Choose versions compatible with the consumer rather than upgrading unrelated packages.

This complete console example uses explicit assembly inclusion, response and void handlers, a pipeline, and a scoped mediator:

```csharp
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using TrueMediator.Contracts;

var services = new ServiceCollection();
services.AddTrueMediator(options =>
{
    options.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
    options.AddOpenBehavior(typeof(LoggingBehavior<,>));
});
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
using var cancellation = new CancellationTokenSource();
var token = cancellation.Token;
Console.WriteLine(await mediator.Send(new Hello("Ada"), token));
await mediator.Send(new Ping(), token);

public sealed record Hello(string Name) : IRequest<string>;
public sealed class HelloHandler : IRequestHandler<Hello, string>
{
    public Task<string> Handle(Hello request, CancellationToken cancellationToken)
        => Task.FromResult($"Hello, {request.Name}!");
}
public sealed record Ping : IRequest;
public sealed class PingHandler : IRequestHandler<Ping>
{
    public Task Handle(Ping request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}
public sealed class LoggingBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request,
        RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        Console.WriteLine(typeof(TRequest).Name);
        return await next().ConfigureAwait(false);
    }
}
```

In a multi-project app, an Application-layer `AddApplicationServices` extension can contain the direct registration lambda; `Assembly.GetExecutingAssembly()` then selects Application. Use `typeof(SomeHandler).Assembly` for another assembly and ensure referenced handlers are accessible. Include a separate contracts assembly too when its requests should be validated. Register ordinary handler dependencies in DI separately. Resolve the mediator from the operation's scope and preserve compatible lifetimes; do not capture scoped dependencies in a singleton or build an extra provider inside host registration.

Use `ICommand`, `ICommand<T>`, and `IQuery<T>` when their intent helps the application. They still use `IRequestHandler<TRequest>` / `IRequestHandler<TRequest,TResponse>` and `Send`; there is no separate command-handler API. Both command forms implement `ICommandBase`. Queries do not automatically enforce read-only access or caching.

`IMediator` combines `ISender` and `IPublisher`; inject the narrower interface when appropriate. Keep explicit registration expressions in the lambda, with no runtime branching or captured configuration.

## Pipeline behavior

`AddOpenBehavior(typeof(Behavior<,>))` registers open request behaviors; `AddPipelineBehavior` accepts open or closed request behaviors. Ordering is outermost first. Preserve the application's intentional order: logging can observe validation failures when outside validation, authorization can precede sensitive validation, and validation can avoid opening transactions for invalid inputs.

`RequestHandlerDelegate<TResponse>` takes no arguments. Use `next()` to continue, return a response to short-circuit, and only invoke the continuation repeatedly when the application's retry and side-effect policy allows replay. Do not assume every generic behavior applies to every request; constraints matter. Void request handlers return `Task`; generic request behaviors use `Unit` as the void response representation internally.

## Streaming

Streams use `IStreamRequest<T>`, `IStreamRequestHandler<TRequest,T>`, and `CreateStream`. A handler example:

```csharp
public sealed record Count(int Limit) : IStreamRequest<int>;
public sealed class CountHandler : IStreamRequestHandler<Count, int>
{
    public async IAsyncEnumerable<int> Handle(Count request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var value = 1; value <= request.Limit; value++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return value;
        }
    }
}
```

Inside an active scope, consume with `await foreach (var value in mediator.CreateStream(new Count(3), token)) { ... }`. Execution begins at enumeration, not creation. Keep scoped dependencies alive through completion or disposal. Cancellation from `CreateStream` or `WithCancellation` flows to the handler.

Implement stream wrappers with `IStreamPipelineBehavior<TRequest,TResponse>` and `IAsyncEnumerable<TResponse> Handle(TRequest request, StreamHandlerDelegate<TResponse> next, CancellationToken cancellationToken)`. Register them with `options.AddStreamPipelineBehavior(typeof(StreamBehavior<,>))`. The delegate is parameterless. For async iterator wrappers, mark the token with `EnumeratorCancellation` and forward it during enumeration. Request pipeline behaviors do not wrap streams.

## Notifications

Implement `INotification` and one or more `INotificationHandler<TNotification>` classes whose `Handle` returns `Task`. Publish with `await mediator.Publish(notification, token)`.

Sequential execution awaits handlers in stable generated order and stops at the first failure or cancellation. Do not treat generated order as a business workflow contract. Parallel execution starts every handler and awaits all of them, including synchronous failures; it overlaps asynchronous work without moving handlers onto background threads. It shares the publication's scope. Avoid parallel operations on a shared `DbContext`.

Only select parallel execution intentionally, with `options.UseNotificationExecutionStrategy<ParallelNotificationExecutionStrategy>()` and `using TrueMediator;`. Custom strategies implement `INotificationExecutionStrategy` and are resolved from the publication scope. Notifications provide in-process dispatch, not durable delivery or an outbox.

## Diagnostics and verification

`TM007` checks concrete closed requests, including unused requests, void requests, and streams, in the registration assembly and explicitly included assemblies. Base-type handlers do not cover derived requests. Abstract/interface/open generic request declarations are excluded. Fix missing handlers or assembly inclusion first. For intentionally unhandled requests, `options.ValidateMissingHandlers(false)` accepts a compile-time Boolean constant; sending one still fails at runtime.

Notifications allow zero handlers by default. `options.ValidateNotificationHandlers(true)` separately enables `TM008` for notifications in that scope. Do not enable it universally for event contracts that legitimately have no local subscriber.

The [CLI guide](https://truemediator.github.io/TrueMediator/docs/cli/) explains optional static checks. With a local TrueMediator source checkout and .NET 11 SDK, run from that checkout:

```sh
dotnet run --project src/TrueMediator.Cli -- doctor --target /path/to/Consumer.slnx --format json
```

Restore consumer dependencies separately first. `doctor` does not restore/build the target. Review confirmed versus potential findings and report incomplete analysis; static success does not prove runtime dependency resolution. Use `pipeline` for static wrapper ordering, never as proof of executed paths.

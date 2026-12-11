# Migrate from MediatR

## Inspect before editing

Determine the installed MediatR version from project/central package files and restore metadata. Inventory registration, contract projects, dispatch overloads, handlers, behaviors, pre/post-processors, exception handlers/actions, notification publisher customization, DI lifetimes, and tests. Consult the corresponding MediatR version's APIs: void handler and continuation signatures differ across versions. Preserve the application's architecture and migrate only the requested scope.

## API mapping

| MediatR usage | TrueMediator 3.x replacement |
| --- | --- |
| `MediatR` package | `TrueMediator` (includes its generator) |
| `MediatR.Contracts` in contract-only projects | `TrueMediator.Contracts` |
| `using MediatR;` for contracts | `using TrueMediator.Contracts;` |
| `AddMediatR(...)` | One direct `AddTrueMediator(options => { ... })` per assembly |
| Assembly scanning configuration | Explicit `RegisterServicesFromAssembly(Assembly.GetExecutingAssembly())` or `typeof(SomeHandler).Assembly` |
| `IRequest<T>` / `IRequestHandler<TRequest,T>` | Same names in `TrueMediator.Contracts`; handler returns `Task<T>` |
| Response-less `IRequest` / handler | `IRequest` / `IRequestHandler<TRequest>` returning `Task` |
| `IMediator`, `ISender`, `IPublisher` | Same interface names in `TrueMediator.Contracts`; check each overload |
| `INotification` / `INotificationHandler<T>` | Same names in `TrueMediator.Contracts`, `Task Handle(...)` |
| `IStreamRequest<T>` / `IStreamRequestHandler<TRequest,T>` | Same names in `TrueMediator.Contracts`; `IAsyncEnumerable<T>` handler |
| `IPipelineBehavior<TRequest,TResponse>` | Same interface name; configure with `AddOpenBehavior(typeof(Behavior<,>))` |
| Stream behavior | `IStreamPipelineBehavior<TRequest,TResponse>` with `AddStreamPipelineBehavior(typeof(Behavior<,>))` |
| Request or stream continuation | TrueMediator delegates are parameterless: call `next()` |

For example, convert registration to the following (the handler and behavior are existing migrated application types):

```csharp
services.AddTrueMediator(options =>
{
    options.RegisterServicesFromAssembly(typeof(CreateOrderHandler).Assembly);
    options.AddOpenBehavior(typeof(LoggingBehavior<,>));
});
```

Use `Microsoft.Extensions.DependencyInjection` for registration and `TrueMediator.Contracts` for migrated contracts. If registration is in another assembly, ensure handlers are accessible and include contracts assemblies when validation should cover them. Do not carry over MediatR helpers, runtime configuration branches, publisher objects, or lifetime options inside this lambda; it is a build-time directive.

Older applications may use `IRequest<Unit>` to express a void operation. Either preserve a response-bearing `IRequest<TrueMediator.Contracts.Unit>` and matching `Task<Unit>` handler, or deliberately convert both sides and call sites to the response-less contract. Do not leave a `Task<Unit>` implementation on `IRequestHandler<TRequest>`.

For a pipeline previously calling `next(cancellationToken)`, use `await next()` in TrueMediator. Retain the `CancellationToken` parameter on `Handle` and forward it to operations the behavior performs; the generated continuation already participates in the dispatch token flow. Apply the same signature check to stream delegates.

## Preserve semantics and flag gaps

- Map behavior order explicitly and test entry/unwind paths, validation short circuits, and exception handling. MediatR processor/exception interfaces are not drop-in TrueMediator APIs; reproduce required semantics in explicit behaviors and tests rather than deleting them.
- Check generic constraints and exact request types. Missing-handler `TM007` diagnostics may reveal contracts not previously exercised. Fix scope or handlers instead of suppressing diagnostics to make migration compile.
- Preserve notification failure behavior. TrueMediator is sequential by default; parallel publication awaits all handlers and shares a scope. MediatR publisher implementations and custom ordering do not map automatically. Port custom strategy logic through `INotificationExecutionStrategy` only when needed.
- Inspect lifetime overrides and validate resolution in real scopes. Do not assume source-generated DI registration reproduces arbitrary MediatR lifetime configuration.
- Inventory object-based dispatch, generic handler registrations, dynamic discovery, and custom extensions. TrueMediator's typed `Send`/`CreateStream` contracts are not evidence of equivalent object-based overloads or arbitrary runtime discovery. Report unsupported use and propose an explicit typed adaptation within scope.
- Keep existing validation and transaction policies until their replacements are verified. The optional integrations have specific semantics described in [integrations](integrations.md); installing them alone does not reproduce custom application behavior.

Build each affected project and run response/void dispatch, behavior-order, notification failure, cancellation, and stream-disposal tests applicable to the app. Remove old packages/usings only after checking remaining references and separate projects. Verify trimming/AOT separately if requested; a successful migration build is not sufficient.

For version-specific comparison, consult [MediatR's source](https://github.com/LuckyPennySoftware/MediatR/tree/main/src) at the tag matching the installed package and the [TrueMediator application patterns](application-patterns.md).

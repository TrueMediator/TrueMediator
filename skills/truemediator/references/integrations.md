# Optional integrations

## FluentValidation

Install `TrueMediator.FluentValidation` alongside `TrueMediator` on .NET 8/10/11. With `using FluentValidation;`, `using TrueMediator.FluentValidation;`, and the DI namespace, register validators separately and add the behavior once in the existing direct lambda:

```csharp
services.AddScoped<IValidator<CreateOrder>, CreateOrderValidator>();
services.AddTrueMediator(options =>
{
    options.RegisterServicesFromAssembly(typeof(CreateOrder).Assembly);
    options.AddOpenBehavior(typeof(FluentValidationBehavior<,>));
});
```

`CreateOrder`, its handler, and `CreateOrderValidator` are application types. Validators run sequentially in DI order through `ValidateAsync`, aggregating failures into FluentValidation's `ValidationException` before the handler runs. No validators means dispatch continues. Cancellation and infrastructure exceptions propagate unchanged. The integration covers response and void requests, not notifications or streams.

Prefer explicit validator registrations for trimming/AOT. Assembly scanning requires the separate `FluentValidation.DependencyInjectionExtensions` package and its own trimming review. Map validation exceptions to HTTP responses in the web layer, exposing only approved details; do not serialize attempted values or arbitrary custom state automatically.

See the [FluentValidation guide](https://truemediator.github.io/TrueMediator/docs/fluentvalidation/).

## EF Core transactions

Install `TrueMediator.EntityFrameworkCore` and a relational provider on .NET 8/10/11. Register the context normally. With `using TrueMediator.EntityFrameworkCore;`, configure a default in the existing registration:

```csharp
services.AddTrueMediator(options =>
{
    options.RegisterServicesFromAssembly(typeof(CreateOrder).Assembly);
    options.UseEntityFrameworkTransactions<ApplicationDbContext>();
});
```

Mark a response or void command with `[Transactional]`, or use `[Transactional(typeof(ApplicationDbContext))]` to select an explicit context. The explicit form overrides the default and works without one. `ApplicationDbContext` must be a concrete accessible closed context, registered in the same scope as the handler. Selecting a different context does not enlist the handler's operations automatically.

- The generator adds the transaction behavior innermost, after configured request behaviors. Do not manually register `EntityFrameworkTransactionBehavior<,,>` as an open behavior.
- Handlers call `SaveChangesAsync(token)` explicitly. The owning behavior commits after successful completion and rolls back on failure/cancellation. Returning a business-failure value is still a normal successful return.
- Queries, streams, notifications, and invalid request declarations cannot receive `[Transactional]` (`TM009`). Missing/invalid contexts produce `TM010`; conflicting command/query intent produces `TM011`.
- Nested marked requests on the same context join the transaction. A failed nested participant marks it failed even if its exception is caught. An external transaction owner remains responsible for rollback. Dispose the affected scope/context before another operation after failure.
- Different contexts do not gain cross-context atomicity. Ambient `TransactionScope` is rejected. Rollback does not undo external effects or reset the change tracker.
- Automatic handler replay is not supplied. Retrying EF strategies require application-owned execution strategy handling and safe replay; do not add blanket retries around mediator dispatch. Commit failures can leave the outcome unknown.

See the [EF Core guide](https://truemediator.github.io/TrueMediator/docs/entity-framework-core/) for transaction ownership and execution-strategy constraints.

## Native AOT and trimming

Core source-generated dispatch supports trimming and Native AOT on .NET 8/10/11. This does not cover every application dependency. Publish and execute the consumer's actual graph for its intended runtime identifier, inspect warnings, and exercise affected paths. Explicit FluentValidation registration is the baseline; test the actual rules and dependencies. EF integration is verified under JIT execution and does not extend the core guarantee to EF, providers, or application models.

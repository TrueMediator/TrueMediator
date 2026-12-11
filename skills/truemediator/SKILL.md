---
name: truemediator
description: Build, review, and troubleshoot .NET applications using TrueMediator, or migrate applications from MediatR to TrueMediator. Use for TrueMediator registration, handlers, pipelines, notifications, streaming, and optional FluentValidation or EF Core integrations.
---

# TrueMediator

Apply TrueMediator 3.x conventions to the user's application. Preserve its architecture and requested scope; CQRS contracts and Clean Architecture are optional choices, not prerequisites.

## Start with the consumer

Inspect project files (including central package versions), target frameworks, existing registration, handlers, behaviors, and DI lifetimes. Confirm the installed version supports any API you introduce. Core supports .NET Standard 2.0, .NET 8, .NET 10, and .NET 11; optional FluentValidation and EF packages target .NET 8/10/11. The repository's .NET 11 build requirement does not require consumers to upgrade to .NET 11.

Read only the references needed for the task:

- [Application patterns](references/application-patterns.md): registration, contracts, pipelines, streaming, notifications, and diagnostics.
- [Optional integrations](references/integrations.md): FluentValidation, EF transactions, and AOT verification.
- [MediatR migration](references/mediatr-migration.md): inspect the source version, map APIs, and preserve application semantics.

## Essential constraints

- Use `TrueMediator.Contracts` for contracts and `Microsoft.Extensions.DependencyInjection` for registration. Handlers return `Task`/`Task<T>`, not `ValueTask`. Forward cancellation into dispatch, I/O, and stream enumeration.
- Keep one direct `AddTrueMediator(options => { ... })` registration lambda per assembly. It is parsed at build time, not executed at runtime. Use direct calls on `options`, supported assembly expressions, and `typeof(...)` behavior arguments; do not hide configuration in variables, helper calls, or conditionals.
- Match handlers to exact concrete request types. Investigate missing handlers and assembly scope before disabling default `TM007` validation. Notifications may have no subscribers; `TM008` validation is separately opt-in.
- Request behaviors run outermost first and continue with parameterless `next()`. Stream behaviors use a separate interface and registration. Keep the DI scope alive until a stream finishes enumeration.
- Notifications are sequential by default. Parallel publication shares the service scope; assess dependencies for concurrent use, especially `DbContext`, before changing strategy.
- Integrations are explicit opt-ins. FluentValidation requires validator DI registration and a behavior. EF requires transaction attributes and context configuration; handlers save explicitly and the generated transaction boundary is innermost.
- Source-generated mediator dispatch does not prove that the entire application or EF provider supports trimming/Native AOT. Publish and execute the actual dependency graph before making that claim.

## Verify the change

Build the affected consumer projects and resolve generator diagnostics. Exercise relevant dispatch paths: response/void requests, behavior order and short circuits, cancellation, notification failures, or deferred stream enumeration. For migrations, compare observable behavior before and after the change. Use existing application tests and focused regression tests where they establish meaningful behavior.

The optional source-available CLI offers `doctor`, `list`, `search`, `inspect`, and `pipeline`. These inspect source and generated topology; they do not prove runtime DI resolution or execution. Other CLI commands are scaffolds. Do not require installing the CLI to use this skill.

For details beyond the bundled guidance, consult the [official documentation](https://truemediator.github.io/TrueMediator/docs/getting-started/) and match examples to the consumer's version.

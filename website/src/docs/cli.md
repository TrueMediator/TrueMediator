# TrueMediator CLI

Use `doctor` to check a TrueMediator application's handlers, registrations, dependencies, and dispatch paths. Findings include severity, confidence, source locations where available, and recommended fixes.

The CLI uses TrueMediator for its own command dispatch. Doctor, Component Explorer (`inspect`, `list`, and `search`), and Pipeline Inspector (`pipeline`) are implemented. The remaining CLI commands are currently scaffolds. The tool is available from source.

## Run from source

Clone the [TrueMediator repository](https://github.com/TrueMediator/TrueMediator) and use the .NET 11 SDK to build its projects. Run these commands from the repository root:

```sh
dotnet run --project src/TrueMediator.Cli -- doctor --help

dotnet run --project src/TrueMediator.Cli -- \
  doctor --target samples/TrueMediator.Sample.Console
```

The console sample has one request, one handler, one notification, and one subscriber. Its mediator calls omit cancellation tokens, so doctor reports two potential warnings. The command exits successfully unless warnings are promoted to errors.

To analyze your application, pass a project, solution (`.sln` or `.slnx`), or directory with `--target` (`-t`). Without a target, doctor searches the current directory and its ancestors. Restore your application's dependencies separately first; doctor reads the existing restore metadata without restoring or building the target.

## Explore your components

Use `list` for a compact catalog, `search <name>` for case-insensitive full or partial name matches, and `inspect [name]` for detailed relationships:

```sh
dotnet run --project src/TrueMediator.Cli -- \
  list --target samples/TrueMediator.Sample.Console

dotnet run --project src/TrueMediator.Cli -- \
  search Hello --target samples/TrueMediator.Sample.Console

dotnet run --project src/TrueMediator.Cli -- \
  inspect Hello --target samples/TrueMediator.Sample.Console --format json
```

All three commands accept `--project`, `--namespace`, `--type`, `--framework`, and `--format text|json` alongside the shared `--target`. Project filters match names or paths; namespace filters include descendants. For example, use `--project Application --namespace MyApp.Orders --type request-handler` to narrow a solution catalog.

Available component categories include requests, commands, queries, streams, their handlers, notifications and subscribers, request/stream behaviors, and notification execution strategies. Inspection shows contracts, response types, constructor dependencies, call sites, registration status, and applicable generated behaviors. Relationships remain scoped to each application registration.

An exact inspection name takes priority over partial matches. Ambiguous names show every candidate and exit with `1`; refine with a full name, a quoted component ID, or a project filter. `inspect` without a name shows all matching components. An empty search is a successful empty result.

Pipeline and registration data comes from the bundled generator's in-memory output. It is not runtime verification. Unresolved or ambiguous mappings are labeled explicitly; missing pipeline information is unknown, not an empty verified pipeline. Source locations are omitted for metadata-only components. JSON contains all inspection details even when using `list` or `search`.

Explorer exits with `0` when catalog analysis completes, `1` for invalid syntax or an absent/ambiguous named inspection, and `2` for incomplete source loading. Generator configuration errors stay visible in the report without failing a completed exploration; use `doctor` to enforce application health in CI.

## Inspect request pipelines

Use `pipeline [request]` to see the final handler, behavior order, request path, and normal response/unwind path. Omit the name to inspect all concrete requests, or use `--behavior <name>` to focus on one behavior's contracts, conditions, exception handling, and applicability.

```sh
dotnet run --project src/TrueMediator.Cli -- \
  pipeline GetTodo --target samples/TrueMediator.Sample.CleanArchitecture/Web

dotnet run --project src/TrueMediator.Cli -- \
  pipeline --behavior LoggingBehaviour --target samples/TrueMediator.Sample.CleanArchitecture/Web

dotnet run --project src/TrueMediator.Cli -- \
  pipeline GetTodo --target samples/TrueMediator.Sample.CleanArchitecture/Web --format mermaid > pipeline.mmd
```

Pipeline Inspector supports `--project`, `--namespace`, `--framework`, and `--format text|json|mermaid`. Here `--project` selects the application composition root, so shared requests can have distinct pipelines in independent applications. Ambiguous request or behavior names require a full name or quoted component ID.

Each pipeline labels its order as source-generated, inferred from configuration, or unknown. **Runtime execution is never claimed as verified.** Included and excluded behaviors have explanations, including generic constraint failures, request/stream mismatches, missing registrations, and potential duplicates. EF transaction wrappers are included when the generator adds them automatically.

Source-visible behavior analysis identifies guards, possible short circuits, and try/catch/finally relationships, including the distinction between awaited and unawaited continuations. Helper/deferred execution and metadata-only behavior bodies remain unknown. Normal response paths are nominal: exceptions, short circuits, and deferred stream enumeration can change runtime execution.

JSON separates input completeness, static topology completeness, and behavior source coverage. A known generated order can have unknown behavior internals. Mermaid output provides forward request edges, reverse normal-response edges, and source exception annotations; import the `.mmd` file into a Mermaid viewer.

The command exits with `0` for resolved static topology, `1` for invalid or ambiguous selectors, and `2` for incomplete source loading or unresolved selected pipelines. No application code or build targets are executed.

## Read the findings

Doctor checks for missing and conflicting handlers, invalid handler signatures, missing registrations, behavior constraint exclusions, and potential dependency injection problems. It also identifies potential circular dispatch, missing cancellation propagation, and handlers without discovered dispatch sites.

It consolidates the bundled TrueMediator generator's diagnostics, including `TM007` for a missing request handler. Other findings include `TMD104` for missing cancellation propagation and `TMD109` for potential circular dispatch.

Every finding is marked **confirmed** or **potential**. A potential finding needs review: an external entry point, a factory registration, or a runtime condition may explain it. Notifications without discovered subscribers are informational by default; use `--notification-severity warning` to promote them.

## Use JSON reports in CI

```sh
dotnet run --project src/TrueMediator.Cli -- \
  doctor --target ./MyApp.slnx --format json --warnings-as-errors
```

JSON is written to standard output and includes component counts, findings, severity totals, health, and an explicit `complete` field. For multi-target projects, scope the check with `--framework net10.0` (or another declared framework) and check other frameworks in separate runs.

| Exit code | Meaning |
| --- | --- |
| `0` | Complete analysis without errors; warnings are allowed by default |
| `1` | Errors, warnings with `--warnings-as-errors`, or invalid CLI syntax |
| `2` | Incomplete analysis or a target that could not be loaded |

Incomplete analysis takes precedence, so it cannot silently pass CI.

## Package a local tool

```sh
dotnet pack src/TrueMediator.Cli -c Release -o artifacts/cli
dotnet tool install --tool-path artifacts/cli-tool \
  --add-source artifacts/cli TrueMediator.Cli

./artifacts/cli-tool/truemediator doctor --target ./MyApp.slnx
```

Use `artifacts/cli-tool/truemediator.exe` on Windows. The installed tool requires the .NET 10 runtime.

## What static analysis can tell you

Doctor supports the TrueMediator 3.x diagnostic model and SDK-style C# projects. It reads source, project XML, local reference packs, and restored compile dependencies. It does not execute your application, run its build tasks or third-party generators, modify its files, or transmit its source code.

Custom build inputs, conditional project settings, missing references, unsupported framework inputs, and unresolved compilation errors are reported as incomplete. Static analysis cannot prove runtime service resolution, dynamic registration, or reachability. Analyze independent applications separately and review findings alongside their confidence and completeness fields.

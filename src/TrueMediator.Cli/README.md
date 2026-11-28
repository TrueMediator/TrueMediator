# TrueMediator CLI

Developer tooling for TrueMediator applications. `doctor` implements offline,
read-only static health diagnostics (F01). Component Explorer (F02) implements
`inspect`, `list`, and `search`. Pipeline Inspector (F03) implements `pipeline`.
The other six commands remain scaffolds.
The CLI itself dispatches typed requests through TrueMediator.

## Run

Use the .NET 11 SDK to build the repository; installed tools need .NET 10.

```sh
dotnet run --project src/TrueMediator.Cli -- doctor --help
dotnet run --project src/TrueMediator.Cli -- doctor --target ./MyApp.slnx
dotnet run --project src/TrueMediator.Cli -- doctor -t ./src/App/App.csproj --format json
dotnet run --project src/TrueMediator.Cli -- doctor --warnings-as-errors --notification-severity warning
```

`--target` (`-t`) accepts a project, solution (`.sln` or `.slnx`), or directory.
When omitted, doctor searches the current directory, then its ancestors: a single
solution takes priority over a single project. Ambiguous targets require explicit
selection. Project references are followed, including projects not listed directly
in the solution. All discovered source projects contribute component counts.

Running without a command displays help. Every command supports `--help`;
`--version` reports the tool version.

## Doctor checks

- Discovers requests (including commands, queries, and streams), request handlers,
  notifications, subscribers, and pipeline behaviors across C# projects.
- Runs the bundled TrueMediator 3.x generator in memory and consolidates its
  `TM001`–`TM011` diagnostics: configuration, accessibility, constructors,
  duplicates, open handlers, behavior constraints, missing handlers/subscribers,
  transaction configuration, and conflicting request intent.
- Finds missing or potentially conflicting handlers across the analyzed target.
- Checks handler interface implementations and signatures.
- Explains generic behavior constraints that exclude particular requests without
  treating an intentional pipeline exclusion as an error.
- Reports notifications without discovered subscribers (informational by default;
  use `--notification-severity warning` to promote these findings).
- Identifies handlers without discovered dispatch sites, handlers whose assemblies
  are absent from discovered registrations, and unregistered pipeline behaviors.
- Detects potential circular dispatch and mediator calls that omit cancellation.
- Follows constructor dependency chains through visible DI registrations and
  reports potential missing services, conflicting registrations, dependency cycles,
  and singleton/scoped captures.
- Reports source compilation failures and unsupported/incomplete analysis explicitly.

Findings have stable identifiers, severity, confidence (`confirmed` or `potential`),
a project path, an explanation, a recommended resolution, and source locations
where available. Unused handlers, missing static dependencies, and dispatch cycles
are potential findings, since external entry points, factories, and runtime
branches can change the actual behavior. Generator diagnostics are downgraded to
potential confidence when project analysis is incomplete.

## Component Explorer

Use `list` for a compact catalog, `search <name>` for case-insensitive full or
partial name matches, and `inspect [name]` for detailed relationships. Without a
name, `inspect` shows all matching components. An exact name takes priority over
partial matches in `inspect`; duplicate names are shown as ambiguous instead of
silently selecting a component. Refine with a fully qualified name, a quoted
component ID from JSON, or a project filter.

```sh
dotnet run --project src/TrueMediator.Cli -- list -t ./MyApp.slnx
dotnet run --project src/TrueMediator.Cli -- search Order -t ./MyApp.slnx
dotnet run --project src/TrueMediator.Cli -- inspect CreateOrder -t ./MyApp.slnx
dotnet run --project src/TrueMediator.Cli -- list -t ./MyApp.slnx --project Application --namespace MyApp.Orders --type request
dotnet run --project src/TrueMediator.Cli -- inspect -t ./MyApp.slnx --format json --framework net10.0
```

All three commands accept `--target`, `--project`, `--namespace`, `--type`,
`--format text|json`, and `--framework`. Filters combine with AND. Project names
and paths use case-insensitive substring matching; namespace filters include the
specified namespace and its descendants, with namespace segment boundaries.

Supported `--type` values are `request`, `command`, `query`, `stream-request`,
`request-handler`, `stream-handler`, `notification`, `notification-handler`,
`behavior`, `stream-behavior`, and `notification-strategy`. Command/query types
also belong to the request category. Abstract declarations and open generic
templates are identified explicitly; their presence does not imply dispatchability.

Inspection includes request/response contracts, request-to-handler mappings,
notification subscribers, constructor dependencies, source locations, Send and
CreateStream sites, Publish sites, and applicable pipeline behaviors. Registration
and relationship results are scoped to each discovered AddTrueMediator composition
root, so independent applications can have different handlers for a shared request.
Metadata components from explicitly included assemblies, referenced messages, and
generated pipelines are included; source locations are unavailable for metadata-only
types. Compact text output shows names, categories, projects, and source locations;
JSON includes all inspection fields for every command.

Applicable behaviors and generated DI registrations are read from the CLI's trusted
TrueMediator generator output, including constraints, streaming, and implicit
transaction behaviors. `registered` means present in generated registration code,
not runtime-verified. `configured` distinguishes a behavior whose constraints exclude
all generated requests from an instantiated behavior. Manual/external container
registrations and execution of composition roots are not verified.

Mappings explicitly distinguish `resolved`, `inferred`, `ambiguous`, `unresolved`,
and `unknown`. Calls through interface/base message types retain unresolved global
call sites and attach inferred candidate sites to matching components. Reflection,
wrapper methods, and dynamically assembled calls can hide relationships. Missing
or invalid generated pipelines remain unknown, rather than being reported as empty
pipelines. Filters select components but preserve relationship targets, scopes,
global call sites, and diagnostics from the full target for context.

Explorer exit codes are `0` for a completed catalog/search, `1` for invalid syntax
or an absent/ambiguous named inspection, and `2` for incomplete loading. A search
with no matches is an empty successful result. Explorer remains usable when the
generator reports configuration errors; unlike `doctor`, those findings do not
fail an otherwise completed catalog operation. JSON includes `complete`, `selection`,
projects/frameworks, total and filtered components, calls, and diagnostics.

## Pipeline Inspector

Use `pipeline [request]` to inspect a request's wrapper order, final handler,
request path, and normal response/unwind path. Omit the name to inspect all
concrete discovered requests. Exact names take priority over partial matches;
ambiguous names require a full name or quoted component ID.

```sh
dotnet run --project src/TrueMediator.Cli -- pipeline GetTodo -t samples/TrueMediator.Sample.CleanArchitecture/Web
dotnet run --project src/TrueMediator.Cli -- pipeline AddNote -t samples/TrueMediator.Sample.EntityFrameworkCore --format json
dotnet run --project src/TrueMediator.Cli -- pipeline GetTodo -t samples/TrueMediator.Sample.CleanArchitecture/Web --format mermaid > pipeline.mmd
dotnet run --project src/TrueMediator.Cli -- pipeline --behavior LoggingBehaviour -t samples/TrueMediator.Sample.CleanArchitecture/Web
```

The feature accepts `--target`, `--project`, `--namespace`, `--behavior`,
`--framework`, and `--format text|json|mermaid`. In this command, `--project`
selects **composition roots**, not the project containing the request declaration:
a shared request can have a different pipeline in each application. Namespace
filters narrow request and behavior declarations. `--behavior` selects an
individual behavior's details and applicability while preserving full pipeline
paths. It can be used with a request name or on its own.

Every pipeline states its order evidence: `sourceGenerated`,
`inferredFromConfiguration`, or `unknown`. Source-generated data comes from the
tool's bundled generator, including implicit EF transaction behaviors. Inferred
paths are explicitly incomplete. **No output is runtime-verified**, and the tool
does not execute the application. Normal response paths reverse wrapper order;
short circuits, thrown exceptions, and deferred streaming can change the actual
runtime path.

Behavior assessments distinguish included, excluded, unregistered, and unknown
states. They include generated positions (including repeated occurrences), closed
types, generic constraint explanations, and configuration locations. Constraint
checks use batched Roslyn probes in memory. Discovered behaviors are not assumed
to be registered; `TMP001` is informational and means "register if expected."
`TMP002` flags potentially duplicated registrations/occurrences; repetition can be
intentional, and different closed registrations may target different requests.

Behavior details include generic contracts, constraints, constructor dependencies,
and source-visible Handle control flow. Conditions and possible early returns
are identified, as are lexical catch/finally relationships, filters, rethrows,
and possible fallback returns. A continuation awaited inside a try is distinguished
from an unawaited continuation, where async failures may escape. These are source
observations, not proofs of every runtime branch or failure mode. Helpers, aliases,
lambdas, and local functions can defer continuation use and are marked accordingly;
metadata-only bodies have explicitly unknown control flow. Request and stream
Handle implementations are reported separately when a behavior implements both.

JSON exposes `inputsComplete`, `complete` (selected static pipeline topology),
`behaviorFlowComplete` (selected behavior source coverage), and `runtimeVerified`
(always false). A known topology can still have partial behavior source coverage.
Missing composition roots, invalid generator configuration, unresolved handlers,
or unavailable generated order cannot masquerade as a verified empty pipeline.

Mermaid output is a standalone flowchart: forward request edges, dotted normal
response edges, and source exception annotations. Duplicate wrappers use distinct
node IDs. Import the `.mmd` file into a Mermaid viewer; text and JSON retain full
constraint and control-flow details.

Exit codes: `0` for resolved static topology, `1` for invalid syntax or absent/
ambiguous selectors, and `2` for incomplete inputs or selected pipelines. Metadata
or deferred behavior source can leave `behaviorFlowComplete` false without failing
an otherwise resolved static topology.

## Doctor reports and CI

Text is the default format. JSON (`--format json`) is written only to standard
output and includes the target, `complete`, component counts, sorted findings,
`analyzedProjects` with framework selections, severity totals, and `health` (`healthy`, `review`, `unhealthy`, or `incomplete`).
Reports contain no timestamps and use deterministic ordering for identical input.

```sh
truemediator doctor -t ./MyApp.slnx --format json --warnings-as-errors > doctor.json
```

| Exit | Meaning |
| --- | --- |
| `0` | Analysis completed without errors; warnings are allowed by default |
| `1` | Confirmed/static errors, warnings with `--warnings-as-errors`, or invalid CLI syntax |
| `2` | Analysis is incomplete or the target could not be loaded |

Incomplete analysis takes precedence over other findings, so an incomplete report
cannot pass CI. Informational findings do not fail a check. The other command
scaffolds still return `2` and a “not implemented” message on standard error.

## Supported analysis and limitations

The diagnostic model supports **TrueMediator 3.x** and SDK-style C# projects.
Doctor and Explorer share a loader for project XML, C# source, local framework reference packs, and existing
`obj/project.assets.json` compile assets. Restore the target separately before
running doctor if it has package dependencies. The tool does not restore packages,
use the network, run MSBuild, load target assemblies for execution, run third-party
analyzers/generators, execute application code, or modify application files.
Only the tool's own trusted TrueMediator generator runs, in memory.

This source loader is intentionally bounded; it does not claim to reproduce every
MSBuild configuration. It reads unconditional properties from the nearest
`Directory.Build.props` and the project, ordinary source files, explicit non-glob
Compile Include/Remove entries, references, implicit usings, and project references.
It models the default **Debug** preprocessor symbols. Custom build targets/imports,
conditional or computed source/reference inputs, Compile globs, missing assets or
reference packs, source compilation failures, and unsupported framework inputs are
reported as incomplete. Other generators' output is not executed or inferred.
For multi-target projects, pass `--framework net10.0` (or another declared TFM) to
explicitly scope a run. Without a selection it analyzes `net10.0` when declared,
otherwise the first target, and marks the report incomplete. Referenced projects
use the consuming project’s framework when available. Check other frameworks in
separate CI runs; the JSON report lists the framework selected for every project.

Static checks cannot prove runtime DI resolution, dynamic registration/discovery,
reflection-based dispatch, runtime reachability, or branch-dependent recursion.
Visible registrations are gathered across the analyzed source; analyze each
application separately when a solution contains independent composition roots.
This is not a runtime health assessment. Findings must be reviewed with their
confidence and completeness fields.

## Structure

The CLI uses vertical slices: each feature owns its command, options, mediator
requests, handlers, and supporting code. Types stay in separate files.

```text
Program.cs                  DI and TrueMediator registration
CliCommands.cs              Root command composition
Common/                     Shared CLI plumbing and read-only source/generator analysis
Features/
  Doctor/                   Command, request, handler, analysis, and reports
  Explorer/                 Commands, requests, handlers, component discovery, and reports
  Pipeline/                 Command, selection, constraints, control flow, paths, and reports
  Graph/                    Graph command, request, and handler
  Monitor/                  Monitor command, request, and handler
  Diagnose/                 Diagnose command, request, and handler
  Lint/                     Lint command, request, and handler
  Generate/                 Generate command, request, and handler
  Docs/                     Docs command, request, and handler
```

Doctor, Explorer, and Pipeline tests are grouped under their respective folders in
`tests/TrueMediator.Cli.Tests/Features/`.
To add a feature, keep its code inside its feature folder and register its command
in `CliCommands.cs`. `Common/` holds only code shared across features. Features
other than Doctor, Explorer, and Pipeline remain placeholders.

## Test and package

```sh
dotnet test tests/TrueMediator.Cli.Tests -c Release
dotnet pack src/TrueMediator.Cli -c Release -o artifacts/cli
dotnet tool install --tool-path artifacts/cli-tool --add-source artifacts/cli TrueMediator.Cli
./artifacts/cli-tool/truemediator doctor --help
```

On Windows use `artifacts/cli-tool/truemediator.exe`. The existing library release
workflow does not publish the CLI automatically.

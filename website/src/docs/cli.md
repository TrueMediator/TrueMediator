# TrueMediator CLI

Use `doctor` to check a TrueMediator application's handlers, registrations, dependencies, and dispatch paths. Findings include severity, confidence, source locations where available, and recommended fixes.

The CLI uses TrueMediator for its own command dispatch. Doctor is implemented; the other CLI commands are currently scaffolds. The tool is available from source.

## Run from source

Clone the [TrueMediator repository](https://github.com/TrueMediator/TrueMediator) and use the .NET 11 SDK to build its projects. Run these commands from the repository root:

```sh
dotnet run --project src/TrueMediator.Cli -- doctor --help

dotnet run --project src/TrueMediator.Cli -- \
  doctor --target samples/TrueMediator.Sample.Console
```

The console sample has one request, one handler, one notification, and one subscriber. Its mediator calls omit cancellation tokens, so doctor reports two potential warnings. The command exits successfully unless warnings are promoted to errors.

To analyze your application, pass a project, solution (`.sln` or `.slnx`), or directory with `--target` (`-t`). Without a target, doctor searches the current directory and its ancestors. Restore your application's dependencies separately first; doctor reads the existing restore metadata without restoring or building the target.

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

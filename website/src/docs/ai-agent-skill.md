# AI agent skill

Install the `truemediator` Agent Skill to give a compatible coding agent guidance for building, reviewing, and migrating applications using TrueMediator 3.x. It covers source-generated registration, handlers, pipeline order, notifications, streaming, optional FluentValidation and EF Core integrations, and migration from MediatR.

The skill is a portable folder containing `SKILL.md` and bundled references. Codex UI metadata is included; the guidance itself is agent-neutral. It does not install NuGet packages or change your application until you ask your agent to do that work.

## Install with the Skills CLI

With Node.js and npm available, run this from your application repository:

```sh
npx skills add TrueMediator/TrueMediator --skill truemediator
```

Choose your agent when prompted. To select Codex or Claude Code explicitly:

```sh
npx skills add TrueMediator/TrueMediator --skill truemediator --agent codex
npx skills add TrueMediator/TrueMediator --skill truemediator --agent claude-code
```

The default installation is project-scoped. Add `--global` to make the skill available across projects for the selected agent:

```sh
npx skills add TrueMediator/TrueMediator --skill truemediator --agent codex --global
```

For other supported agents, use the installer's selection prompt. See the [Skills CLI reference](https://github.com/vercel-labs/skills/blob/main/docs/commands.md) for agent selection and installation options. The remote command requires the skill to be present in the public repository revision being installed.

## Manual installation

Download or clone the [TrueMediator repository](https://github.com/TrueMediator/TrueMediator), then copy the entire `skills/truemediator` folder, including `references` and `agents`, into your agent's skill directory. Keep the references beside `SKILL.md`; copying just that file loses the detailed guidance.

For a project installation, Codex supports `.agents/skills/truemediator/` and Claude Code supports `.claude/skills/truemediator/` within your application repository. For a personal installation, use Codex's `~/.agents/skills/truemediator/` or Claude Code's `~/.claude/skills/truemediator/`. See the official [Codex skill locations](https://learn.chatgpt.com/docs/build-skills) and [Claude Code skill documentation](https://code.claude.com/docs/en/skills). Other agents may use different directories; follow their Agent Skills installation instructions.

Reload your agent session if the newly installed skill does not appear. No TrueMediator source checkout is required after the skill folder has been installed.

## Use the skill

Compatible agents can select the skill automatically for relevant tasks. You can also invoke it explicitly. In Codex, for example:

```text
Use $truemediator to add a CreateOrder command and handler to this application.
Follow the existing architecture and forward cancellation.
```

Other agents may expose an invocation such as `/truemediator`, or accept a request to use the installed `truemediator` skill. Example tasks:

- “Use the truemediator skill to review our registration, behavior order, and scoped dependencies.”
- “Use the truemediator skill to migrate this application's MediatR handlers and registration while preserving notification failure semantics.”
- “Use the truemediator skill to add streaming and keep the DI scope alive during enumeration.”

The skill tells the agent to inspect your installed package versions and target frameworks first. It distinguishes library constraints from optional architectural preferences, and asks the agent to verify the affected application behavior. Instructions help guide an agent; review generated changes and run your application's tests.

## Continue with the documentation

- [Getting started](getting-started.md)
- [Pipeline behaviors](pipeline-behaviors.md)
- [FluentValidation integration](fluentvalidation.md)
- [EF Core transactions](entity-framework-core.md)

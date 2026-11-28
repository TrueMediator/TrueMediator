using System.CommandLine;
using TrueMediator.Cli.Common;
using TrueMediator.Cli.Features.Diagnose;
using TrueMediator.Cli.Features.Docs;
using TrueMediator.Cli.Features.Doctor;
using TrueMediator.Cli.Features.Explorer;
using TrueMediator.Cli.Features.Generate;
using TrueMediator.Cli.Features.Graph;
using TrueMediator.Cli.Features.Lint;
using TrueMediator.Cli.Features.Monitor;
using TrueMediator.Cli.Features.Pipeline;
using TrueMediator.Contracts;

namespace TrueMediator.Cli;

internal static class CliCommands
{
    internal static RootCommand Create(ISender sender)
    {
        var root = new RootCommand("Developer tools for TrueMediator applications.");
        var target = new TargetOption();
        root.Options.Add(target);

        root.Subcommands.Add(new DoctorCommand(sender, target));
        root.Subcommands.Add(new InspectCommand(sender, target));
        root.Subcommands.Add(new ListCommand(sender, target));
        root.Subcommands.Add(new SearchCommand(sender, target));
        root.Subcommands.Add(new PipelineCommand(sender, target));
        root.Subcommands.Add(new GraphCommand(sender, target));
        root.Subcommands.Add(new MonitorCommand(sender, target));
        root.Subcommands.Add(new DiagnoseCommand(sender, target));
        root.Subcommands.Add(new LintCommand(sender, target));
        root.Subcommands.Add(new GenerateCommand(sender, target));
        root.Subcommands.Add(new DocsCommand(sender, target));

        return root;
    }
}

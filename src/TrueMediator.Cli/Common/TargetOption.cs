using System.CommandLine;

namespace TrueMediator.Cli.Common;

internal sealed class TargetOption : Option<string?>
{
    internal TargetOption() : base("--target", "-t")
    {
        Description = "Target project, solution, or directory. Defaults to the current directory.";
        Recursive = true;
    }
}

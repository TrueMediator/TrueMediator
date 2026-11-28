using System.CommandLine;
using TrueMediator.Cli.Features.Pipeline;
using PipelineRequest = TrueMediator.Cli.Features.Pipeline.Pipeline;
using Xunit;

namespace TrueMediator.Cli.Tests.Features.Pipeline;

public sealed class PipelineCommandTests
{
    [Fact]
    public async Task Binds_request_and_behavior_selectors_and_all_options_through_the_mediator()
    {
        var sender = new PipelineCommandSender();
        ParseResult parsed = CliCommands.Create(sender).Parse(["-t", "App.slnx", "pipeline", "Orders.Ping", "--behavior", "Logging", "--project", "Web", "--namespace", "Orders", "--framework", "net10.0", "--format", "mermaid"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(0, await parsed.InvokeAsync());
        PipelineRequest request = Assert.IsType<PipelineRequest>(sender.Request);
        Assert.Equal("App.slnx", request.Target);
        Assert.Equal("Orders.Ping", request.Request);
        Assert.Equal(new PipelineOptions("Web", "Orders", "Logging", PipelineOutputFormat.Mermaid, "net10.0"), request.Options);
    }

    [Fact]
    public async Task Supports_behavior_only_and_all_requests_inspection()
    {
        var sender = new PipelineCommandSender();
        ParseResult behavior = CliCommands.Create(sender).Parse(["pipeline", "--behavior", "Logging"]);
        Assert.Empty(behavior.Errors);
        await behavior.InvokeAsync();
        Assert.Null(Assert.IsType<PipelineRequest>(sender.Request).Request);
        Assert.Equal("Logging", Assert.IsType<PipelineRequest>(sender.Request).Options?.Behavior);
        ParseResult all = CliCommands.Create(sender).Parse(["pipeline"]);
        Assert.Empty(all.Errors);
        await all.InvokeAsync();
        Assert.Null(Assert.IsType<PipelineRequest>(sender.Request).Request);
    }

    [Theory]
    [InlineData("--format", "svg")]
    [InlineData("--type", "behavior")]
    [InlineData("--warnings-as-errors", "true")]
    public void Rejects_invalid_or_unrelated_options(string option, string value)
        => Assert.NotEmpty(CliCommands.Create(new PipelineCommandSender()).Parse(["pipeline", option, value]).Errors);
}

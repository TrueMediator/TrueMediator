using System.CommandLine;
using TrueMediator.Cli.Features.Explorer;
using Xunit;

namespace TrueMediator.Cli.Tests.Features.Explorer;

public sealed class ExplorerCommandTests
{
    [Fact]
    public async Task Inspect_binds_all_options_and_an_optional_name_to_the_mediator_request()
    {
        var sender = new ExplorerCommandSender();
        ParseResult parsed = CliCommands.Create(sender).Parse(["-t", "App.slnx", "inspect", "Orders.Ping", "--project", "Application", "--namespace", "Orders", "--type", "request-handler", "--format", "json", "--framework", "net10.0"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(0, await parsed.InvokeAsync());
        Inspect request = Assert.IsType<Inspect>(sender.Request);
        Assert.Equal("App.slnx", request.Target);
        Assert.Equal("Orders.Ping", request.Name);
        Assert.Equal(new ExplorerOptions("Application", "Orders", ExplorerComponentKind.RequestHandler, ExplorerOutputFormat.Json, "net10.0"), request.Options);
    }

    [Theory]
    [InlineData("request", ExplorerComponentKind.Request)]
    [InlineData("stream-request", ExplorerComponentKind.StreamRequest)]
    [InlineData("notification-handler", ExplorerComponentKind.NotificationHandler)]
    [InlineData("stream-behavior", ExplorerComponentKind.StreamBehavior)]
    [InlineData("notification-strategy", ExplorerComponentKind.NotificationStrategy)]
    public async Task List_accepts_documented_component_kind_names(string name, ExplorerComponentKind kind)
    {
        var sender = new ExplorerCommandSender();
        ParseResult parsed = CliCommands.Create(sender).Parse(["list", "--type", name]);
        Assert.Empty(parsed.Errors);
        await parsed.InvokeAsync();
        Assert.Equal(kind, Assert.IsType<ListComponents>(sender.Request).Options!.Type);
    }

    [Fact]
    public async Task Search_has_a_required_name_and_dispatches_through_TrueMediator()
    {
        var sender = new ExplorerCommandSender();
        Assert.NotEmpty(CliCommands.Create(sender).Parse(["search"]).Errors);
        ParseResult parsed = CliCommands.Create(sender).Parse(["search", "Ping", "--target", "App.csproj"]);
        Assert.Empty(parsed.Errors);
        await parsed.InvokeAsync();
        Search request = Assert.IsType<Search>(sender.Request);
        Assert.Equal("Ping", request.Query);
        Assert.Equal("App.csproj", request.Target);
    }

    [Theory]
    [InlineData("--type", "not-a-kind")]
    [InlineData("--type", "0")]
    [InlineData("--type", "request,query")]
    [InlineData("--format", "xml")]
    [InlineData("--warnings-as-errors", "true")]
    public void Explorer_rejects_invalid_or_unrelated_options(string option, string value)
    {
        Assert.NotEmpty(CliCommands.Create(new ExplorerCommandSender()).Parse(["list", option, value]).Errors);
    }
}

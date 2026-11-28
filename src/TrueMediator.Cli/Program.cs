using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using TrueMediator.Cli;
using TrueMediator.Contracts;

var services = new ServiceCollection();
services.AddTrueMediator(options => options.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()));

await using ServiceProvider provider = services.BuildServiceProvider();
await using AsyncServiceScope scope = provider.CreateAsyncScope();
ISender sender = scope.ServiceProvider.GetRequiredService<ISender>();

return await CliCommands.Create(sender).Parse(args.Length == 0 ? ["--help"] : args).InvokeAsync();

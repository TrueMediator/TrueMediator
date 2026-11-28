using TrueMediator.Cli.Common;
using TrueMediator.Contracts;

namespace TrueMediator.Cli.Tests.Features.Pipeline;

internal sealed class PipelineCommandSender : ISender
{
    internal object? Request { get; private set; }
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        Request = request;
        return Task.FromResult((TResponse)(object)new CliResult(0, "", false));
    }
    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest
        => throw new NotSupportedException();
    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}

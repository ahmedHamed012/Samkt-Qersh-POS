using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.Desktop.Hosting;

/// <summary>Runs one application use case in its own DI scope (fresh DbContext, own correlation id).</summary>
public interface IUseCaseRunner
{
    Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default)
        where TService : notnull;

    Task RunAsync<TService>(Func<TService, CancellationToken, Task> action, CancellationToken cancellationToken = default)
        where TService : notnull;
}

internal sealed class UseCaseRunner(IServiceScopeFactory scopes) : IUseCaseRunner
{
    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default)
        where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>(), cancellationToken);
    }

    public async Task RunAsync<TService>(Func<TService, CancellationToken, Task> action, CancellationToken cancellationToken = default)
        where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<TService>(), cancellationToken);
    }
}

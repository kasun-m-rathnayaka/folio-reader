using Microsoft.Extensions.DependencyInjection;

namespace Folio.UI.Services;

/// <summary>
/// Runs a scoped service call (annotations, bookmarks, positions, search, import) in a fresh scope on the thread pool.
/// Components run on the WPF UI thread and SQLite blocks the calling thread, so database work never starts there.
/// </summary>
public sealed class ScopedWork(IServiceScopeFactory scopes)
{
    public Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action, CancellationToken ct = default) where TService : notnull =>
        Task.Run(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TService>());
        }, ct);

    public Task RunAsync<TService>(Func<TService, Task> action, CancellationToken ct = default) where TService : notnull =>
        Task.Run(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<TService>());
        }, ct);
}

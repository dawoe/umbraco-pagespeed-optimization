// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

/// <summary>
/// Holds whether the media exception persistence is ready. Starts pending; <see cref="MediaExceptionMigrationService"/>
/// sets the final status once.
/// </summary>
internal sealed class PersistenceState
{
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int status = (int)PersistenceStatus.Pending;

    /// <summary>
    /// Gets the current status.
    /// </summary>
    public PersistenceStatus Status => (PersistenceStatus)Volatile.Read(ref this.status);

    /// <summary>
    /// Waits until the status is no longer pending.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the wait (not the migration).</param>
    /// <returns><c>true</c> when the persistence is available; <c>false</c> when it is unavailable.</returns>
    public Task<bool> WaitUntilReadyAsync(CancellationToken cancellationToken) => this.ready.Task.WaitAsync(cancellationToken);

    /// <summary>
    /// Marks the persistence as available.
    /// </summary>
    public void SetAvailable()
    {
        Volatile.Write(ref this.status, (int)PersistenceStatus.Available);
        this.ready.TrySetResult(true);
    }

    /// <summary>
    /// Marks the persistence as unavailable.
    /// </summary>
    public void SetUnavailable()
    {
        Volatile.Write(ref this.status, (int)PersistenceStatus.Unavailable);
        this.ready.TrySetResult(false);
    }
}

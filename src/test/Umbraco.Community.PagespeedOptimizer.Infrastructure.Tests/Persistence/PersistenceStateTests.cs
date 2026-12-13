// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.Persistence;

/// <summary>
/// Unit tests for <see cref="PersistenceState"/>.
/// </summary>
[TestFixture]
internal sealed class PersistenceStateTests
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A new state is pending and its wait has not completed.
    /// </summary>
    [Test]
    public void Starts_Pending()
    {
        var state = new PersistenceState();

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(PersistenceStatus.Pending));
            Assert.That(state.WaitUntilReadyAsync(CancellationToken.None).IsCompleted, Is.False);
        });
    }

    /// <summary>
    /// Setting the state available completes the wait with <c>true</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SetAvailable_Sets_Available_And_Wait_Returns_True()
    {
        var state = new PersistenceState();
        var wait = state.WaitUntilReadyAsync(CancellationToken.None);

        state.SetAvailable();
        var first = await wait.WaitAsync(WaitTimeout);
        var later = await state.WaitUntilReadyAsync(CancellationToken.None).WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(PersistenceStatus.Available));
            Assert.That(first, Is.True);
            Assert.That(later, Is.True);
        });
    }

    /// <summary>
    /// Setting the state unavailable completes the wait with <c>false</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SetUnavailable_Sets_Unavailable_And_Wait_Returns_False()
    {
        var state = new PersistenceState();
        var wait = state.WaitUntilReadyAsync(CancellationToken.None);

        state.SetUnavailable();
        var first = await wait.WaitAsync(WaitTimeout);
        var later = await state.WaitUntilReadyAsync(CancellationToken.None).WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(PersistenceStatus.Unavailable));
            Assert.That(first, Is.False);
            Assert.That(later, Is.False);
        });
    }

    /// <summary>
    /// A cancelled wait throws instead of hanging while the state is pending.
    /// </summary>
    [Test]
    public void Wait_Honours_Cancellation_While_Pending()
    {
        var state = new PersistenceState();
        using var cancellation = new CancellationTokenSource();
        var wait = state.WaitUntilReadyAsync(cancellation.Token);

        cancellation.Cancel();

        Assert.That(async () => await wait, Throws.InstanceOf<OperationCanceledException>());
    }
}

// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests;

/// <summary>
/// An <see cref="ILogger{TCategoryName}"/> that keeps every entry in memory, so a test can assert what was logged.
/// Registered as the closed <see cref="ILogger{TCategoryName}"/> of one category: the integration test base replaces
/// the <see cref="ILoggerFactory"/> with a null factory, so a logger provider would never see any entry.
/// </summary>
/// <typeparam name="T">The category type.</typeparam>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<(LogLevel Level, string Message, Exception? Exception)> entries = new();

    /// <summary>
    /// Gets the logged entries, in logging order.
    /// </summary>
    public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries => [.. this.entries];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => this.entries.Enqueue((logLevel, formatter(state, exception), exception));
}

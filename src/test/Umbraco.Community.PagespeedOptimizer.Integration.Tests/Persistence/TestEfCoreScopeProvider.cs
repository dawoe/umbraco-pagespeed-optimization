// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Persistence.EFCore.Scoping;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests.Persistence;

/// <summary>
/// A minimal <see cref="IEFCoreScopeProvider{TDbContext}"/> for running <c>MediaExceptionRepository</c> against a
/// real test database without booting Umbraco. Each scope runs <c>ExecuteWithContextAsync</c> against its own context
/// from the given factory and disposes that context with the scope; <c>Complete()</c> is a no-op (there is no
/// transaction to commit). Members the repository does not use throw <see cref="NotSupportedException"/>.
/// </summary>
internal sealed class TestEfCoreScopeProvider : IEFCoreScopeProvider<PageSpeedOptimizerDbContext>
{
    private readonly Func<PageSpeedOptimizerDbContext> createContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestEfCoreScopeProvider"/> class.
    /// </summary>
    /// <param name="createContext">Creates a context on the test database; the scope disposes it.</param>
    public TestEfCoreScopeProvider(Func<PageSpeedOptimizerDbContext> createContext)
        => this.createContext = createContext;

    /// <inheritdoc />
    public IScopeContext? AmbientScopeContext => throw new NotSupportedException();

    /// <inheritdoc />
    public IEFCoreScope<PageSpeedOptimizerDbContext> CreateScope(
        RepositoryCacheMode repositoryCacheMode = RepositoryCacheMode.Unspecified,
        bool? scopeFileSystems = null)
        => new TestScope(this.createContext);

    /// <inheritdoc />
    public IEFCoreScope<PageSpeedOptimizerDbContext> CreateDetachedScope(
        RepositoryCacheMode repositoryCacheMode = RepositoryCacheMode.Unspecified,
        bool? scopeFileSystems = null)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public void AttachScope(IEFCoreScope<PageSpeedOptimizerDbContext> other) => throw new NotSupportedException();

    /// <inheritdoc />
    public IEFCoreScope<PageSpeedOptimizerDbContext> DetachScope() => throw new NotSupportedException();

    /// <summary>
    /// A scope that lazily creates one context and disposes it with the scope.
    /// </summary>
    private sealed class TestScope : IEFCoreScope<PageSpeedOptimizerDbContext>
    {
        private readonly Func<PageSpeedOptimizerDbContext> createContext;
        private PageSpeedOptimizerDbContext? dbContext;

        /// <summary>
        /// Initializes a new instance of the <see cref="TestScope"/> class.
        /// </summary>
        /// <param name="createContext">Creates the scope's context.</param>
        public TestScope(Func<PageSpeedOptimizerDbContext> createContext) => this.createContext = createContext;

        /// <inheritdoc />
        public IScopeContext? ScopeContext
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public IScopedNotificationPublisher Notifications => throw new NotSupportedException();

        /// <inheritdoc />
        public ILockingMechanism Locks => throw new NotSupportedException();

        /// <inheritdoc />
        public RepositoryCacheMode RepositoryCacheMode => throw new NotSupportedException();

        /// <inheritdoc />
        public IsolatedCaches IsolatedCaches => throw new NotSupportedException();

        /// <inheritdoc />
        public Guid InstanceId => throw new NotSupportedException();

        /// <inheritdoc />
        public int CreatedThreadId => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<T> ExecuteWithContextAsync<T>(Func<PageSpeedOptimizerDbContext, Task<T>> method)
        {
            ArgumentNullException.ThrowIfNull(method);
            return method(this.GetContext());
        }

        /// <inheritdoc />
        public Task ExecuteWithContextAsync<T>(Func<PageSpeedOptimizerDbContext, Task> method)
        {
            ArgumentNullException.ThrowIfNull(method);
            return method(this.GetContext());
        }

        /// <inheritdoc />
        public bool Complete() => true;

        /// <inheritdoc />
        public void ReadLock(params int[] lockIds) => throw new NotSupportedException();

        /// <inheritdoc />
        public void WriteLock(params int[] lockIds) => throw new NotSupportedException();

        /// <inheritdoc />
        public void WriteLock(TimeSpan timeout, int lockId) => throw new NotSupportedException();

        /// <inheritdoc />
        public void ReadLock(TimeSpan timeout, int lockId) => throw new NotSupportedException();

        /// <inheritdoc />
        public void EagerWriteLock(params int[] lockIds) => throw new NotSupportedException();

        /// <inheritdoc />
        public void EagerWriteLock(TimeSpan timeout, int lockId) => throw new NotSupportedException();

        /// <inheritdoc />
        public void EagerReadLock(TimeSpan timeout, int lockId) => throw new NotSupportedException();

        /// <inheritdoc />
        public void EagerReadLock(params int[] lockIds) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Dispose()
        {
            this.dbContext?.Dispose();
            this.dbContext = null;
        }

        private PageSpeedOptimizerDbContext GetContext() => this.dbContext ??= this.createContext();
    }
}

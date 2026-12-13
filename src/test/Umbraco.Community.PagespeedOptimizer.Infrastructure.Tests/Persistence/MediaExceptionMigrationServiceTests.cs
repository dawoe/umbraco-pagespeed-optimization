// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.PagespeedOptimizer.Core.Caching;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.TestSupport;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.Persistence;

/// <summary>
/// Unit tests for <see cref="MediaExceptionMigrationService"/>.
/// </summary>
[TestFixture]
internal sealed class MediaExceptionMigrationServiceTests
{
    private const string KnownProviderName = "Microsoft.Data.Sqlite";

    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    private TimerAwareTimeProvider time = null!;
    private PersistenceState state = null!;
    private Mock<IRuntimeState> runtimeState = null!;
    private RuntimeLevel level;
    private Mock<IDbContextFactory<PageSpeedOptimizerDbContext>> factory = null!;
    private Mock<IMediaExceptionCache> cache = null!;
    private CapturingLogger<MediaExceptionMigrationService> logger = null!;
    private ConcurrentQueue<string> calls = null!;
    private MediaExceptionMigrationService? service;

    /// <summary>
    /// Creates the shared fakes. By default Umbraco runs, the provider is known, the migration and the rebuild succeed.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.time = new TimerAwareTimeProvider(DateTimeOffset.UtcNow);
        this.state = new PersistenceState();
        this.level = RuntimeLevel.Run;
        this.runtimeState = new Mock<IRuntimeState>();
        this.runtimeState.Setup(r => r.Level).Returns(() => this.level);
        this.factory = new Mock<IDbContextFactory<PageSpeedOptimizerDbContext>>();
        this.factory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new PageSpeedOptimizerDbContext(
                new DbContextOptionsBuilder<PageSpeedOptimizerDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options));
        this.calls = new ConcurrentQueue<string>();
        this.cache = new Mock<IMediaExceptionCache>();
        this.cache.Setup(c => c.RebuildAsync())
            .Returns(() =>
            {
                this.calls.Enqueue($"rebuild:{this.state.Status}");
                return Task.CompletedTask;
            });
        this.logger = new CapturingLogger<MediaExceptionMigrationService>();
    }

    /// <summary>
    /// Stops the service.
    /// </summary>
    /// <returns>A task.</returns>
    [TearDown]
    public async Task TearDown()
    {
        if (this.service is not null)
        {
            await this.service.StopAsync(CancellationToken.None);
            this.service.Dispose();
            this.service = null;
        }
    }

    /// <summary>
    /// Constructing the service, as the host does for every hosted service before any starts, resolves neither the
    /// context factory nor the cache.
    /// </summary>
    [Test]
    public void Constructing_Resolves_Neither_Factory_Nor_Cache()
    {
        this.service = this.CreateService(KnownProviderName);

        Assert.That(this.calls, Is.Empty);
    }

    /// <summary>
    /// Nothing happens while Umbraco installs, and neither the context factory nor the cache is resolved; once it runs,
    /// the provider name is read and the migration runs once (Review Focus 1: the connection string may only exist once
    /// the install finished).
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Waits_Until_Runtime_Is_Run_Then_Migrates_Once()
    {
        this.level = RuntimeLevel.Install;
        var providerNameReadLevels = new ConcurrentQueue<RuntimeLevel>();
        this.service = this.CreateService(KnownProviderName, onProviderNameRead: () => providerNameReadLevels.Enqueue(this.level));

        await this.service.StartAsync(CancellationToken.None);
        await this.time.TimerCreated.WaitAsync(WaitTimeout);
        this.time.Advance(TimeSpan.FromSeconds(1));
        this.time.Advance(TimeSpan.FromSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(this.calls, Is.Empty);
            Assert.That(providerNameReadLevels, Is.Empty);
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Pending));
        });

        this.level = RuntimeLevel.Run;
        this.time.Advance(TimeSpan.FromSeconds(1));

        Assert.That(await this.state.WaitUntilReadyAsync(CancellationToken.None).WaitAsync(WaitTimeout), Is.True);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);
        Assert.Multiple(() =>
        {
            Assert.That(this.calls.Count(c => c == "migrate"), Is.EqualTo(1));
            Assert.That(this.calls.Count(c => c == "resolve:factory"), Is.EqualTo(1));
            Assert.That(providerNameReadLevels, Is.Not.Empty);
            Assert.That(providerNameReadLevels, Is.All.EqualTo(RuntimeLevel.Run));
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Available));
        });
    }

    /// <summary>
    /// After a successful migration the state becomes available and the cache is rebuilt once, after the migration.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Sets_Available_And_Rebuilds_Cache_After_Successful_Migration()
    {
        this.service = this.CreateService(KnownProviderName);

        await this.service.StartAsync(CancellationToken.None);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Available));
            Assert.That(this.calls, Is.EqualTo(new[] { "resolve:factory", "migrate", "resolve:cache", "rebuild:Available" }));
            Assert.That(this.logger.Errors, Is.Empty);
            Assert.That(this.logger.Informations, Does.Contain("Page Speed Optimizer: media exceptions table is ready."));
        });
        this.cache.Verify(c => c.RebuildAsync(), Times.Once);
    }

    /// <summary>
    /// An unknown provider with image optimization enabled logs an error naming it and makes persistence unavailable,
    /// without migrating or rebuilding the cache.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unknown_Provider_Sets_Unavailable_And_Logs_Error_When_Image_Optimization_Enabled()
    {
        this.service = this.CreateService("Some.Unknown", imageOptimizationEnabled: true);

        await this.service.StartAsync(CancellationToken.None);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Unavailable));
            Assert.That(this.logger.Errors, Has.Count.EqualTo(1));
            Assert.That(this.logger.Errors[0], Does.StartWith("Page Speed Optimizer:").And.Contain("Some.Unknown"));
            Assert.That(this.logger.Warnings, Is.Empty);
            Assert.That(this.calls, Is.Empty);
        });
        this.cache.Verify(c => c.RebuildAsync(), Times.Never);
        this.factory.Verify(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// An unknown provider with image optimization disabled is only a warning; persistence is still unavailable.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unknown_Provider_Sets_Unavailable_And_Logs_Warning_When_Disabled()
    {
        this.service = this.CreateService("Some.Unknown", imageOptimizationEnabled: false);

        await this.service.StartAsync(CancellationToken.None);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Unavailable));
            Assert.That(this.logger.Errors, Is.Empty);
            Assert.That(this.logger.Warnings, Has.Count.EqualTo(1));
            Assert.That(this.logger.Warnings[0], Does.StartWith("Page Speed Optimizer:").And.Contain("Some.Unknown"));
            Assert.That(this.calls, Is.Empty);
        });
        this.cache.Verify(c => c.RebuildAsync(), Times.Never);
    }

    /// <summary>
    /// A failing migration is logged with its exception and makes persistence unavailable; the cache is not rebuilt and
    /// nothing escapes the background service.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Failed_Migration_Sets_Unavailable_And_Logs_Error()
    {
        var failure = new InvalidOperationException("boom");
        this.service = this.CreateService(KnownProviderName, migrate: (_, _) => throw failure);

        await this.service.StartAsync(CancellationToken.None);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(this.service.ExecuteTask.IsCompletedSuccessfully, Is.True);
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Unavailable));
            Assert.That(this.logger.Errors, Has.Count.EqualTo(1));
            Assert.That(this.logger.Errors[0], Does.StartWith("Page Speed Optimizer:"));
            Assert.That(this.logger.ErrorExceptions[0], Is.SameAs(failure));
            Assert.That(this.calls, Does.Not.Contain("resolve:cache"));
        });
        this.cache.Verify(c => c.RebuildAsync(), Times.Never);
    }

    /// <summary>
    /// A failing cache rebuild is logged, but the persistence stays available (the table exists; the next cache
    /// refresh can rebuild it).
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Failed_Cache_Rebuild_Keeps_Available_And_Logs_Error()
    {
        var failure = new InvalidOperationException("rebuild failed");
        this.cache.Setup(c => c.RebuildAsync()).ThrowsAsync(failure);
        this.service = this.CreateService(KnownProviderName);

        await this.service.StartAsync(CancellationToken.None);
        await this.service.ExecuteTask!.WaitAsync(WaitTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(this.service.ExecuteTask.IsCompletedSuccessfully, Is.True);
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Available));
            Assert.That(this.logger.Errors, Has.Count.EqualTo(1));
            Assert.That(this.logger.Errors[0], Does.StartWith("Page Speed Optimizer:"));
            Assert.That(this.logger.ErrorExceptions[0], Is.SameAs(failure));
        });
    }

    /// <summary>
    /// Stopping before Umbraco runs leaves the state pending and migrates nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Stopping_Before_Run_Leaves_State_Pending()
    {
        this.level = RuntimeLevel.Install;
        this.service = this.CreateService(KnownProviderName);

        await this.service.StartAsync(CancellationToken.None);
        await this.time.TimerCreated.WaitAsync(WaitTimeout);
        await this.service.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(this.state.Status, Is.EqualTo(PersistenceStatus.Pending));
            Assert.That(this.calls, Is.Empty);
        });
    }

    private MediaExceptionMigrationService CreateService(
        string providerName,
        Func<PageSpeedOptimizerDbContext, CancellationToken, Task>? migrate = null,
        Action? onProviderNameRead = null,
        bool imageOptimizationEnabled = true)
    {
        var connectionStrings = new Mock<IOptionsMonitor<ConnectionStrings>>();
        connectionStrings.Setup(m => m.CurrentValue).Returns(() =>
        {
            onProviderNameRead?.Invoke();
            return new ConnectionStrings { ConnectionString = "Data Source=test", ProviderName = providerName };
        });

        var knownProvider = new Mock<IPageSpeedOptimizerDatabaseProvider>();
        knownProvider.SetupGet(p => p.ProviderName).Returns(KnownProviderName);

        // Records when the service resolves what reaches Umbraco's pooled DbContext factory: on a fresh install that
        // must not happen before Umbraco runs, or the context options are fixed without a connection string.
        var serviceProvider = new ServiceCollection()
            .AddSingleton(_ =>
            {
                this.calls.Enqueue("resolve:factory");
                return this.factory.Object;
            })
            .AddSingleton(_ =>
            {
                this.calls.Enqueue("resolve:cache");
                return this.cache.Object;
            })
            .BuildServiceProvider();
        var settings = new PageSpeedOptimizerSettings { ImageOptimization = { Enabled = imageOptimizationEnabled } };

        var result = new MediaExceptionMigrationService(
            this.runtimeState.Object,
            this.state,
            new DatabaseProviderSelector([knownProvider.Object]),
            connectionStrings.Object,
            serviceProvider,
            Options.Create(settings),
            this.time,
            this.logger);
        result.MigrateAsync = migrate ?? ((_, _) =>
        {
            this.calls.Enqueue("migrate");
            return Task.CompletedTask;
        });
        return result;
    }
}

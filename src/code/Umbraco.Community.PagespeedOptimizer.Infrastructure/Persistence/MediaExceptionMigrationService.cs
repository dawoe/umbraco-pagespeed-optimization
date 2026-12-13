// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.PagespeedOptimizer.Core.Caching;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

/// <summary>
/// Migrates the media exceptions table once Umbraco runs, sets the <see cref="PersistenceState"/> and then builds the
/// media exception cache. A missing database provider or a failed migration makes the persistence unavailable instead
/// of stopping the site.
/// </summary>
/// <remarks>
/// The host constructs every hosted service before any starts, which on a fresh install is before the connection string
/// exists. Umbraco's pooled DbContext factory fixes its options the first time it is resolved, so this constructor must
/// not take anything that reaches it (the context factory, the repository, the cache): they are resolved from the
/// service provider once the migration can run.
/// </remarks>
internal sealed class MediaExceptionMigrationService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IRuntimeState runtimeState;
    private readonly PersistenceState persistenceState;
    private readonly DatabaseProviderSelector providerSelector;
    private readonly IOptionsMonitor<ConnectionStrings> connectionStrings;
    private readonly IServiceProvider serviceProvider;
    private readonly PageSpeedOptimizerSettings settings;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<MediaExceptionMigrationService> logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionMigrationService"/> class.
    /// </summary>
    /// <param name="runtimeState">Umbraco's runtime state.</param>
    /// <param name="persistenceState">The persistence state this service sets.</param>
    /// <param name="providerSelector">The database provider selector.</param>
    /// <param name="connectionStrings">Umbraco's connection strings, read once Umbraco runs.</param>
    /// <param name="serviceProvider">
    /// The service provider; the context factory is resolved from it after a provider matched, and the media exception
    /// cache after a successful migration.
    /// </param>
    /// <param name="settings">The page speed optimizer settings.</param>
    /// <param name="timeProvider">The time provider.</param>
    /// <param name="logger">The logger.</param>
    public MediaExceptionMigrationService(
        IRuntimeState runtimeState,
        PersistenceState persistenceState,
        DatabaseProviderSelector providerSelector,
        IOptionsMonitor<ConnectionStrings> connectionStrings,
        IServiceProvider serviceProvider,
        IOptions<PageSpeedOptimizerSettings> settings,
        TimeProvider timeProvider,
        ILogger<MediaExceptionMigrationService> logger)
    {
        this.runtimeState = runtimeState;
        this.persistenceState = persistenceState;
        this.providerSelector = providerSelector;
        this.connectionStrings = connectionStrings;
        this.serviceProvider = serviceProvider;
        this.settings = settings.Value;
        this.timeProvider = timeProvider;
        this.logger = logger;
    }

    /// <summary>
    /// Gets or sets the migration call. Defaults to <c>Database.MigrateAsync</c>; unit tests replace it.
    /// </summary>
    internal Func<PageSpeedOptimizerDbContext, CancellationToken, Task> MigrateAsync { get; set; } =
        (dbContext, cancellationToken) => dbContext.Database.MigrateAsync(cancellationToken);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // During an install the connection string may not exist yet; it is read only once Umbraco runs.
            if (this.runtimeState.Level != RuntimeLevel.Run)
            {
                using var timer = new PeriodicTimer(PollInterval, this.timeProvider);
                while (this.runtimeState.Level != RuntimeLevel.Run)
                {
                    if (!await timer.WaitForNextTickAsync(stoppingToken))
                    {
                        return;
                    }
                }
            }

            if (await this.MigrateOnceAsync(stoppingToken))
            {
                await this.RebuildCacheAsync();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping before the migration finished: the state stays pending.
        }
    }

    private async Task<bool> MigrateOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            string? providerName = this.connectionStrings.CurrentValue.ProviderName;
            if (this.providerSelector.Select(providerName) is null)
            {
                // With image optimization switched off the media exceptions are not used, so it is only a warning.
                this.logger.Log(
                    this.settings.ImageOptimization.Enabled ? LogLevel.Error : LogLevel.Warning,
                    "Page Speed Optimizer: no database provider is registered for '{ProviderName}'. Media exceptions are disabled.",
                    providerName);
                this.persistenceState.SetUnavailable();
                return false;
            }

            IDbContextFactory<PageSpeedOptimizerDbContext> factory =
                this.serviceProvider.GetRequiredService<IDbContextFactory<PageSpeedOptimizerDbContext>>();
            await using PageSpeedOptimizerDbContext dbContext = await factory.CreateDbContextAsync(cancellationToken);
            await this.MigrateAsync(dbContext, cancellationToken);
            this.persistenceState.SetAvailable();
            this.logger.LogInformation("Page Speed Optimizer: media exceptions table is ready.");
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            this.logger.LogError(ex, "Page Speed Optimizer: migrating the media exceptions table failed. Media exceptions are disabled.");
            this.persistenceState.SetUnavailable();
            return false;
        }
    }

    private async Task RebuildCacheAsync()
    {
        try
        {
            await this.serviceProvider.GetRequiredService<IMediaExceptionCache>().RebuildAsync();
        }
        catch (Exception ex)
        {
            // The table exists, so the persistence stays available; the next cache refresh rebuilds the cache.
            this.logger.LogError(ex, "Page Speed Optimizer: building the media exception cache failed.");
        }
    }
}

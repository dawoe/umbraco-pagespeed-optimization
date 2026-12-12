// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite;

/// <summary>
/// The media exception database provider for SQLite. Its migrations live in this assembly; the migrations history
/// table stays EF Core's default <c>__EFMigrationsHistory</c>, where existing sites already recorded the shipped
/// migration.
/// </summary>
internal sealed class SqliteDatabaseProvider : IPageSpeedOptimizerDatabaseProvider
{
    /// <inheritdoc />
    public string ProviderName => Constants.ProviderNames.SQLLite;

    /// <inheritdoc />
    public void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.UseSqlite(connectionString, sqlite => sqlite
            .MigrationsAssembly(typeof(SqliteDatabaseProvider).Assembly.GetName().Name));
    }
}

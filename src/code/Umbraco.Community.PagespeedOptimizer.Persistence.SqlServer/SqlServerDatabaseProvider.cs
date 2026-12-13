// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer;

/// <summary>
/// The media exception database provider for SQL Server. Its migrations live in this assembly; the migrations history
/// table stays EF Core's default <c>__EFMigrationsHistory</c>, where existing sites already recorded the shipped
/// migration.
/// </summary>
internal sealed class SqlServerDatabaseProvider : IPageSpeedOptimizerDatabaseProvider
{
    /// <inheritdoc />
    public string ProviderName => Constants.ProviderNames.SQLServer;

    /// <inheritdoc />
    public void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.UseSqlServer(connectionString, sqlServer => sqlServer
            .MigrationsAssembly(typeof(SqlServerDatabaseProvider).Assembly.GetName().Name));
    }
}

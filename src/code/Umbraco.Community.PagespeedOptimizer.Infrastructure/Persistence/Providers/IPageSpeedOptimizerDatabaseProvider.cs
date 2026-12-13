// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

/// <summary>
/// Configures the page speed optimizer DbContext for one database provider.
/// </summary>
internal interface IPageSpeedOptimizerDatabaseProvider
{
    /// <summary>
    /// Gets the name of Umbraco's database provider this provider serves, for example <c>Microsoft.Data.Sqlite</c>.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Configures the DbContext options to use this database provider.
    /// </summary>
    /// <param name="options">The DbContext options builder.</param>
    /// <param name="connectionString">The connection string.</param>
    void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString);
}

// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite;

/// <summary>
/// Creates the context for <c>dotnet ef</c> with the SQLite provider, so the tools need no running site.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PageSpeedOptimizerDbContext>
{
    /// <inheritdoc />
    public PageSpeedOptimizerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PageSpeedOptimizerDbContext>();
        new SqliteDatabaseProvider().ConfigureDbContext(options, "Data Source=:memory:");
        return new PageSpeedOptimizerDbContext(options.Options);
    }
}

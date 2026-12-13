// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer;

/// <summary>
/// Creates the context for <c>dotnet ef</c> with the SQL Server provider, so the tools need no running site or server.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PageSpeedOptimizerDbContext>
{
    /// <inheritdoc />
    public PageSpeedOptimizerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PageSpeedOptimizerDbContext>();
        new SqlServerDatabaseProvider().ConfigureDbContext(options, "Server=.;Database=design");
        return new PageSpeedOptimizerDbContext(options.Options);
    }
}

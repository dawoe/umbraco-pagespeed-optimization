// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Community.PagespeedOptimizer.Infrastructure;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer;

/// <summary>
/// Registers the SQL Server media exception database provider. Runs before <see cref="InfrastructureComposer"/>, which
/// registers the provider selector.
/// </summary>
[ComposeBefore(typeof(InfrastructureComposer))]
internal sealed class SqlServerPersistenceComposer : IComposer
{
    /// <inheritdoc />
    public void Compose(IUmbracoBuilder builder) => builder.Services.AddSingleton<IPageSpeedOptimizerDatabaseProvider, SqlServerDatabaseProvider>();
}

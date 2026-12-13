// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;
using Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite;
using Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.Persistence.Providers;

/// <summary>
/// Unit tests for the SQLite and SQL Server database providers, their migrations and their composers.
/// </summary>
[TestFixture]
internal sealed class ProviderTests
{
    /// <summary>
    /// The shipped migration ID, recorded in <c>__EFMigrationsHistory</c> on existing sites.
    /// </summary>
    private const string ShippedInitialCreateId = "20260630132738_InitialCreate";

    /// <summary>
    /// The SQLite provider serves Umbraco's SQLite provider name.
    /// </summary>
    [Test]
    public void Sqlite_Provider_Name_Is_Umbraco_Sqlite_Name() =>
        Assert.That(new SqliteDatabaseProvider().ProviderName, Is.EqualTo(Constants.ProviderNames.SQLLite));

    /// <summary>
    /// The SQL Server provider serves Umbraco's SQL Server provider name.
    /// </summary>
    [Test]
    public void SqlServer_Provider_Name_Is_Umbraco_SqlServer_Name() =>
        Assert.That(new SqlServerDatabaseProvider().ProviderName, Is.EqualTo(Constants.ProviderNames.SQLServer));

    /// <summary>
    /// Each provider configures its own assembly as the migrations assembly and leaves the history table at EF's default.
    /// </summary>
    /// <param name="providerType">The provider type.</param>
    /// <param name="connectionString">A connection string the provider accepts (no connection is opened).</param>
    [TestCase(typeof(SqliteDatabaseProvider), "Data Source=:memory:")]
    [TestCase(typeof(SqlServerDatabaseProvider), "Server=.;Database=design")]
    public void ConfigureDbContext_Uses_Own_Assembly_For_Migrations(Type providerType, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(providerType);

        var provider = (IPageSpeedOptimizerDatabaseProvider)Activator.CreateInstance(providerType)!;
        var options = new DbContextOptionsBuilder<PageSpeedOptimizerDbContext>();

        provider.ConfigureDbContext(options, connectionString);

        var extension = RelationalOptionsExtension.Extract(options.Options);
        Assert.Multiple(() =>
        {
            Assert.That(extension.MigrationsAssembly, Is.EqualTo(providerType.Assembly.GetName().Name));
            Assert.That(extension.MigrationsHistoryTableName, Is.Null);
            Assert.That(extension.MigrationsHistoryTableSchema, Is.Null);
        });
    }

    /// <summary>
    /// Each provider assembly holds only the shipped <c>InitialCreate</c> migration, with the shipped ID, so a
    /// regenerated migration with a new timestamp fails fast.
    /// </summary>
    [Test]
    public void Both_Providers_Have_Only_The_Shipped_InitialCreate()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MigrationIds(typeof(SqliteDatabaseProvider).Assembly), Is.EqualTo(new[] { ShippedInitialCreateId }));
            Assert.That(MigrationIds(typeof(SqlServerDatabaseProvider).Assembly), Is.EqualTo(new[] { ShippedInitialCreateId }));
        });
    }

    /// <summary>
    /// The composer of each provider registers exactly that provider as a singleton.
    /// </summary>
    /// <param name="composerType">The composer type.</param>
    /// <param name="providerType">The provider type.</param>
    [TestCase(typeof(SqlitePersistenceComposer), typeof(SqliteDatabaseProvider))]
    [TestCase(typeof(SqlServerPersistenceComposer), typeof(SqlServerDatabaseProvider))]
    public void Composers_Register_Their_Provider(Type composerType, Type providerType)
    {
        ArgumentNullException.ThrowIfNull(composerType);
        ArgumentNullException.ThrowIfNull(providerType);

        var services = new ServiceCollection();
        var builder = new UmbracoBuilder(services, new ConfigurationBuilder().Build(), new TypeLoader(Mock.Of<ITypeFinder>(), Mock.Of<ILogger<TypeLoader>>()));
        var composer = (IComposer)Activator.CreateInstance(composerType)!;

        composer.Compose(builder);

        var registrations = services.Where(d => d.ServiceType == typeof(IPageSpeedOptimizerDatabaseProvider)).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(registrations, Has.Count.EqualTo(1));
            Assert.That(registrations[0].ImplementationType, Is.EqualTo(providerType));
            Assert.That(registrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
            Assert.That(composerType.GetCustomAttribute<ComposeBeforeAttribute>()?.RequiringType, Is.EqualTo(typeof(InfrastructureComposer)));
        });
    }

    private static string[] MigrationIds(Assembly assembly) =>
        [.. assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t))
            .Select(t => t.GetCustomAttribute<MigrationAttribute>()?.Id)
            .OfType<string>()
            .Order(StringComparer.Ordinal)];
}
